using Akka.Actor;
using Fex.Core.Files;
using Fex.Core.Tests;
using Fex.Windows.Files;

namespace Fex.Windows.Tests.Files;

/// <summary>The real Windows engine, without dialogs, in temporary folders. Deleted files are restored again.</summary>
public sealed class FileOperationsTests : IDisposable
{
    private readonly ActorSystem _system = ActorSystem.Create("test", "akka.loglevel = WARNING");
    private readonly TempFolder _temp = new();
    private readonly FileOperations _operations;

    public FileOperationsTests() => _operations = new(
        _system.ActorOf(Props.Create(() => new OperationsActor(new FileOperationRunner(), FileOperationOptions.Silent))));

    public void Dispose()
    {
        _system.Dispose();
        _temp.Dispose();
    }

    private Task<FileOperationResult> Run(params FileStep[] steps) => _operations.Run(new FileOperationRequest(steps));

    private string PathOf(string name) => Path.Combine(_temp.Path, name);

    private async Task Undo()
    {
        var result = await _operations.Undo();
        Assert.Null(result.Error);
        Assert.False(result.Aborted);
    }

    private async Task UndoFails(string reason)
    {
        var before = Snapshot();
        var result = await _operations.Undo();
        Assert.Contains(reason, result.Error);
        Assert.Equal(before, Snapshot());
    }

    private string[] Snapshot() =>
        [.. Directory.GetFileSystemEntries(_temp.Path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];

    [Fact]
    public async Task Copy_and_undo()
    {
        var file = _temp.File("a.txt", "a");
        var target = _temp.Folder("target");

        var result = await Run(new FileStep(FileStepKind.Copy, file, target.Path));

        Assert.Equal([new FileStepResult(FileStepKind.Copy, file, PathOf(@"target\a.txt"), true)], result.Steps);
        Assert.Equal("a", File.ReadAllText(PathOf(@"target\a.txt")));

        await Undo();
        Assert.False(File.Exists(PathOf(@"target\a.txt")));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task Copied_folder_is_reported_once()
    {
        var folder = _temp.Folder("folder");
        _temp.File(@"folder\1.txt");
        _temp.File(@"folder\2.txt");
        var target = _temp.Folder("target");

        var result = await Run(new FileStep(FileStepKind.Copy, folder.Path, target.Path));

        Assert.Equal(PathOf(@"target\folder"), Assert.Single(result.Steps).Result);
        await Undo();
        Assert.Empty(Directory.GetFileSystemEntries(target.Path));
    }

    [Fact]
    public async Task Copy_next_to_the_original_gets_a_new_name()
    {
        var file = _temp.File("a.txt", "a");

        var result = await _operations.Run(FileNames.Transfer([file], _temp.Location, move: false));

        var copy = Assert.Single(result.Steps).Result!;
        Assert.NotEqual(file, copy);
        Assert.Equal(".txt", Path.GetExtension(copy));
        Assert.Equal("a", File.ReadAllText(copy));
    }

    [Fact]
    public async Task Move_and_undo()
    {
        var file = _temp.File("a.txt", "a");
        var target = _temp.Folder("target");

        await Run(new FileStep(FileStepKind.Move, file, target.Path));
        Assert.False(File.Exists(file));

        await Undo();
        Assert.Equal("a", File.ReadAllText(file));
        Assert.Empty(Directory.GetFileSystemEntries(target.Path));
    }

    [Fact]
    public async Task Rename_several_and_undo()
    {
        _temp.File("x.jpg", "x");
        _temp.File("y.png", "y");
        _temp.Folder("z");
        var items = new[] { "x.jpg", "y.png", "z" }.Select(n => DiskFolderReader.ReadItem(_temp.Location, n)!).ToList();

        await _operations.Run(new FileOperationRequest(FileNames.RenameAll(items, "Trip", _ => false)));
        Assert.Equal([PathOf("Trip (1).jpg"), PathOf("Trip (2).png"), PathOf("Trip (3)")], Snapshot());

        await Undo();
        Assert.Equal([PathOf("x.jpg"), PathOf("y.png"), PathOf("z")], Snapshot());
    }

    [Fact]
    public async Task Rename_that_only_changes_case_and_undo()
    {
        var file = _temp.File("a.txt");

        await Run(new FileStep(FileStepKind.Rename, file, Name: "A.txt"));
        Assert.Equal([PathOf("A.txt")], Snapshot());

        await Undo();
        Assert.Equal([PathOf("a.txt")], Snapshot());
    }

    [Fact]
    public async Task New_folder_and_undo()
    {
        var result = await Run(new FileStep(FileStepKind.CreateFolder, _temp.Path, Name: "New folder"));

        Assert.Equal(PathOf("New folder"), Assert.Single(result.Steps).Result);
        Assert.True(Directory.Exists(PathOf("New folder")));

        await Undo();
        Assert.False(Directory.Exists(PathOf("New folder")));
    }

    [Fact]
    public async Task Delete_goes_to_the_recycle_bin_and_can_be_undone()
    {
        var file = _temp.File("a.txt", "precious");
        var folder = _temp.Folder("folder");
        _temp.File(@"folder\inside.txt", "inside");

        var result = await Run(new FileStep(FileStepKind.Delete, file), new FileStep(FileStepKind.Delete, folder.Path));
        Assert.Empty(Snapshot());
        Assert.All(result.Steps, s => Assert.Contains("$Recycle.Bin", s.Result, StringComparison.OrdinalIgnoreCase));

        await Undo();
        Assert.Equal("precious", File.ReadAllText(file));
        Assert.Equal("inside", File.ReadAllText(PathOf(@"folder\inside.txt")));
    }

    [Fact]
    public async Task Permanent_delete_cannot_be_undone()
    {
        var file = _temp.File("a.txt");

        var result = await _operations.Run(new FileOperationRequest(
            [new FileStep(FileStepKind.Delete, file)], FileOperationOptions.Permanent));

        Assert.False(File.Exists(file));
        Assert.Null(Assert.Single(result.Steps).Result);
        Assert.Empty((await _operations.Undo()).Steps);
    }

    [Fact]
    public async Task Undo_runs_from_the_latest_to_the_oldest()
    {
        var file = _temp.File("1.txt");
        await Run(new FileStep(FileStepKind.Rename, file, Name: "2.txt"));
        await Run(new FileStep(FileStepKind.Rename, PathOf("2.txt"), Name: "3.txt"));

        await Undo();
        Assert.Equal([PathOf("2.txt")], Snapshot());
        await Undo();
        Assert.Equal([PathOf("1.txt")], Snapshot());
        await Undo();
        Assert.Equal([PathOf("1.txt")], Snapshot());
    }

    [Fact]
    public async Task Changed_copy_is_not_removed()
    {
        var target = _temp.Folder("target");
        await Run(new FileStep(FileStepKind.Copy, _temp.File("a.txt", "a"), target.Path));
        File.WriteAllText(PathOf(@"target\a.txt"), "work of an hour");

        await UndoFails("was changed");
    }

    [Fact]
    public async Task Used_new_folder_is_not_removed()
    {
        await Run(new FileStep(FileStepKind.CreateFolder, _temp.Path, Name: "New folder"));
        _temp.File(@"New folder\a.txt");

        await UndoFails("no longer empty");
    }

    [Fact]
    public async Task Undo_never_replaces_another_file()
    {
        var file = _temp.File("a.txt", "old");
        await Run(new FileStep(FileStepKind.Rename, file, Name: "b.txt"));
        _temp.File("a.txt", "new");

        await UndoFails("already another");
    }

    [Fact]
    public async Task Moved_item_that_is_gone()
    {
        var target = _temp.Folder("target");
        await Run(new FileStep(FileStepKind.Move, _temp.File("a.txt"), target.Path));
        File.Delete(PathOf(@"target\a.txt"));

        await UndoFails("no longer exists");
    }

    [Fact]
    public async Task Missing_source_is_an_error_and_changes_nothing()
    {
        var result = await Run(new FileStep(FileStepKind.Copy, PathOf("missing"), _temp.Path));

        Assert.True(result.Aborted);
        Assert.NotNull(result.Error);
    }
}
