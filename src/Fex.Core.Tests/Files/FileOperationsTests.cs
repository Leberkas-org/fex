using Akka.Actor;
using Fex.Core.Files;

namespace Fex.Core.Tests.Files;

/// <summary>Which operation is undone while others are still running. A stand-in takes the place of Windows.</summary>
public sealed class FileOperationsTests : IDisposable, IFileOperationRunner
{
    private readonly TempFolder _temp = new();
    private readonly ActorSystem _system = ActorSystem.Create("test");
    private readonly List<(FileOperationRequest Request, TaskCompletionSource<FileOperationResult> Reply)> _started = [];
    private readonly SemaphoreSlim _starts = new(0);

    public void Dispose()
    {
        _system.Terminate().GetAwaiter().GetResult();
        _temp.Dispose();
    }

    Task<FileOperationResult> IFileOperationRunner.Run(FileOperationRequest request)
    {
        var reply = new TaskCompletionSource<FileOperationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _started.Add((request, reply));
        _starts.Release();
        return reply.Task;
    }

    private FileOperations Create(TimeSpan? undoWait = null) => new(_system.ActorOf(
        Props.Create(() => new OperationsActor(this, FileOperationOptions.None, undoWait ?? TimeSpan.FromMinutes(1)))));

    private async Task Started() => Assert.True(await _starts.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

    /// <summary>A folder is created, but Windows has not reported the end yet.</summary>
    private async Task<(Task<FileOperationResult> Result, Action Finish)> Begin(FileOperations operations, string name)
    {
        var path = _temp.Folder(name).Path;
        var result = operations.Run(new([new FileStep(FileStepKind.CreateFolder, _temp.Path, Name: name)]));
        await Started();
        var reply = _started[^1].Reply;
        return (result, () => reply.SetResult(new([new FileStepResult(FileStepKind.CreateFolder, path, path, true)], false, null)));
    }

    /// <summary>What the latest operation of the stand-in reverses.</summary>
    private string Undone() => Path.GetFileName(Assert.Single(_started[^1].Request.Steps).Source);

    [Fact]
    public async Task Undo_waits_for_what_was_running_when_the_user_asked()
    {
        var operations = Create();
        var first = await Begin(operations, "first");
        first.Finish();
        await first.Result;
        var second = await Begin(operations, "second");

        var undo = operations.Undo();
        var third = await Begin(operations, "third");
        Assert.False(undo.IsCompleted);

        // Asking again meanwhile does not undo two of them.
        Assert.Empty((await operations.Undo()).Steps);
        second.Finish();
        await Started();
        Assert.Equal("second", Undone());
        _started[^1].Reply.SetResult(new([new FileStepResult(FileStepKind.Delete, _started[^1].Request.Steps[0].Source, null, true)], false, null));
        Assert.Single((await undo).Steps);

        third.Finish();
        await third.Result;
        _ = operations.Undo();
        await Started();
        Assert.Equal("third", Undone());
    }

    [Fact]
    public async Task Long_operation_does_not_keep_the_user_from_undoing_an_earlier_one()
    {
        var operations = Create(TimeSpan.FromMilliseconds(100));
        var first = await Begin(operations, "first");
        first.Finish();
        await first.Result;
        await Begin(operations, "long");
        _ = operations.Undo();
        await Started();
        Assert.Equal("first", Undone());
    }

    [Fact]
    public async Task Undo_ends_if_the_running_operation_did_nothing()
    {
        var operations = Create();
        await Begin(operations, "x");
        var undo = operations.Undo();
        _started[^1].Reply.SetException(new IOException("failed"));
        Assert.Empty((await undo.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).Steps);
    }
}
