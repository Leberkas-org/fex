using Fex.Core.ContextMenu;
using Fex.Core.Files;
using Fex.Core.Navigation;
using Fex.Core.Tests;
using Fex.Windows.ContextMenu;
using Fex.Windows.Files;
using Fex.Windows.Navigation;

namespace Fex.Windows.Tests.Files;

public sealed class ShellInfoTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private static T OnShellThread<T>(Func<T> work) => new DeviceThreads().Run(Core.Navigation.Location.ThisPc, work).Result;

    [Fact]
    public void Names_are_ordered_like_in_explorer()
    {
        string[] names = ["file10.txt", "File2.txt", "file1.txt", "a", "_x", "1", "01"];

        Assert.Equal(["_x", "01", "1", "a", "file1.txt", "File2.txt", "file10.txt"], names.Order(new ExplorerNameComparer()));
    }

    [Fact]
    public void Type_names_come_from_windows()
    {
        var names = new ShellTypeNames();
        _temp.Folder("folder");
        _temp.File("a.exe");
        _temp.File("a.unknown-type");
        string Of(string name) => names.GetTypeName(DiskFolderReader.ReadItem(_temp.Location, name)!);

        Assert.All(["folder", "a.exe", "a.unknown-type"], n => Assert.NotEmpty(Of(n)));
        Assert.Contains("UNKNOWN-TYPE", Of("a.unknown-type"));
        Assert.Equal(3, new[] { Of("folder"), Of("a.exe"), Of("a.unknown-type") }.Distinct().Count());
    }

    [Theory]
    [InlineData(16)]
    [InlineData(48)]
    public void Icons_have_the_requested_size_and_are_partly_transparent(int size)
    {
        var folder = _temp.Folder("folder");

        var icon = OnShellThread(() => new ShellImages().LoadIcon(folder.Path, size))!;

        Assert.Equal((size, size), (icon.Width, icon.Height));
        var alpha = icon.Pixels.Where((_, i) => i % 4 == 3).ToList();
        Assert.Contains((byte)0, alpha);
        Assert.Contains((byte)255, alpha);
    }

    [Fact]
    public void Thumbnail_shows_the_content_the_right_way_up()
    {
        // Red above blue, as an uncompressed bitmap, which is stored bottom row first.
        const int size = 64;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("BM"u8);
        writer.Write(54 + size * size * 4);
        writer.Write(0);
        writer.Write(54);
        writer.Write(40);
        writer.Write(size);
        writer.Write(size);
        writer.Write((short)1);
        writer.Write((short)32);
        writer.Write(new byte[24]);
        for (var i = 0; i < size * size; i++)
            writer.Write(i < size * size / 2 ? 0xFF0000FF : 0xFFFF0000);
        var path = Path.Combine(_temp.Path, "a.bmp");
        File.WriteAllBytes(path, stream.ToArray());

        var image = OnShellThread(() => new ShellImages().LoadThumbnail(path, size))!;

        PixelIs(image, 2, blue: 0, red: 255);
        PixelIs(image, image.Height - 3, blue: 255, red: 0);
    }

    private static void PixelIs(PixelImage image, int row, byte blue, byte red)
    {
        var offset = (row * image.Width + image.Width / 2) * 4;
        Assert.InRange(image.Pixels[offset], blue - 20, blue + 20);
        Assert.InRange(image.Pixels[offset + 2], red - 20, red + 20);
    }

    [Fact]
    public void Text_file_without_a_picture_has_no_thumbnail_and_missing_files_no_icon()
    {
        var file = _temp.File("a.unknown-type");

        Assert.Null(OnShellThread(() => new ShellImages().LoadThumbnail(file, 64)));
        Assert.Null(OnShellThread(() => new ShellImages().LoadIcon(file + "missing", 16)));
    }

    [Fact]
    public void Colors_are_multiplied_with_their_alpha()
    {
        foreach (var size in new[] { 16, 24, 48 })
        {
            var icon = OnShellThread(() => new ShellImages().LoadIcon(Path.Combine(Environment.SystemDirectory, "notepad.exe"), size))!;
            Assert.Contains(icon.Pixels.Chunk(4), p => p[3] is > 0 and < 255);
            Assert.All(icon.Pixels.Chunk(4), p => Assert.True(p[0] <= p[3] && p[1] <= p[3] && p[2] <= p[3]));
        }

        byte[] straight = [200, 100, 0, 128, 10, 20, 30, 0], multiplied = [100, 50, 0, 128, 0, 0, 0, 0], none = [1, 2, 3, 0];
        ShellImages.FixAlpha(straight);
        Assert.Equal([100, 50, 0, 128, 0, 0, 0, 0], straight);
        ShellImages.FixAlpha(multiplied);
        Assert.Equal([100, 50, 0, 128, 0, 0, 0, 0], multiplied);
        ShellImages.FixAlpha(none);
        Assert.Equal([1, 2, 3, 255], none);
    }

    [Fact]
    public void Quick_access_defaults_are_in_order()
    {
        var folders = KnownFolders.ForQuickAccess().ToList();

        // Not every machine has a Screenshots folder.
        Assert.InRange(folders.Count, 3, 4);
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), folders[0]);
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), folders[2]);
        Assert.All(folders, f => Assert.True(Directory.Exists(f)));
    }

    [Fact]
    public void Defaults_are_the_folders_of_the_first_start()
    {
        var defaults = KnownFolders.Defaults();
        var folders = KnownFolders.ForQuickAccess().Select(LocationParser.FromPath).Cast<FolderLocation>().ToList();

        Assert.All(folders, f => Assert.True(defaults.Contains(f)));
        Assert.Equal(FolderSymbol.Person, defaults.ItemFor(folders[0]).Symbol);
        Assert.All(folders[1..3], f => Assert.Equal(FolderSymbol.None, defaults.ItemFor(f).Symbol));
        Assert.All(folders.Skip(3), f => Assert.Equal(FolderSymbol.Picture, defaults.ItemFor(f).Symbol));
    }

    [Fact]
    public void Missing_known_folders_are_left_out()
    {
        var profile = new Guid("5E6C858F-0E22-4760-9AFE-EA3317B67173");

        Assert.Single(KnownFolders.Find([Guid.NewGuid(), profile]));
    }

    [Theory]
    [InlineData("rename", ShellMenuCommand.Rename)]
    [InlineData("NewFolder", ShellMenuCommand.New)]
    [InlineData(".txt", ShellMenuCommand.New)]
    [InlineData("properties", ShellMenuCommand.None)]
    [InlineData(null, ShellMenuCommand.None)]
    public void Menu_commands_the_app_handles_itself(string? verb, ShellMenuCommand command) =>
        Assert.Equal(command, ShellMenu.Recognize(verb));
}
