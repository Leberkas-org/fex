using Fex.Core.Files;
using Fex.Core.Navigation;
using Fex.Core.Settings;

namespace Fex.Core.Tests.Settings;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private SettingsStore Open(params string[] firstPins) => new(_temp.Path, () => firstPins);

    private static FolderLocation Folder(string path) => (FolderLocation)LocationParser.FromPath(path);

    [Fact]
    public void First_start_uses_the_default_pins_only_once()
    {
        using (var first = Open(@"C:\Users", @"C:\Windows"))
        {
            Assert.Equal([Folder(@"C:\Users"), Folder(@"C:\Windows")], first.Pins);
            first.Unpin(Folder(@"C:\Users"));
        }

        using var second = Open(@"C:\Users", @"C:\Windows");
        Assert.Equal([Folder(@"C:\Windows")], second.Pins);
    }

    [Fact]
    public void Everything_survives_a_restart()
    {
        var view = new FolderView(FolderViewMode.LargeIcons, SortColumn.Size, true, [new(SortColumn.Name, 300)]);
        using (var first = Open())
        {
            first.Update(s => s with { WindowWidth = 1234, ShowHiddenItems = true });
            first.Remember(Folder(@"C:\Users"), view);
            first.Pin(Folder(@"C:\Temp"));
        }

        using var second = Open();
        Assert.Equal(1234, second.Current.WindowWidth);
        Assert.True(second.Current.ShowHiddenItems);
        Assert.Equal([Folder(@"C:\Temp")], second.Pins);
        var restored = second.ViewOf(Folder(@"c:\users"));
        Assert.Equal((view.Mode, view.Sort), (restored.Mode, restored.Sort));
        Assert.Equal(view.Columns, restored.Columns);
        Assert.Equal(FolderView.Default, second.ViewOf(Location.ThisPc));
    }

    [Fact]
    public void Earlier_settings_keep_the_views_of_repositories()
    {
        _temp.File("settings.json", "{ \"ShowPreviewPane\": true, \"RepositoryView\": \"Changes\" }");
        using var store = Open();
        Assert.Equal((RepositoryView.Changes, false), (store.Current.RepositoryView, store.Current.PrefersSolution));
    }

    [Fact]
    public void Folder_hidden_in_the_taskbar_menu_comes_back_when_it_is_unpinned()
    {
        using (var first = Open(@"C:\a", @"C:\b", @"C:\c"))
        {
            var changes = 0;
            first.Changed += () => changes++;
            first.HideInJumpList([@"C:\a", @"C:\b"]);
            first.PinAt(0, [Folder(@"C:\b")]);
            Assert.Equal([@"C:\a", @"C:\b"], first.Current.JumpListHidden);
            Assert.Equal(0, changes);
        }

        using (var second = Open())
        {
            Assert.Equal([@"C:\a", @"C:\b"], second.Current.JumpListHidden);
            second.Unpin(Folder(@"c:\A"));
            second.Pin(Folder(@"C:\a"));
            Assert.Equal([@"C:\b"], second.Current.JumpListHidden);
        }

        using var third = Open();
        Assert.Equal([@"C:\b"], third.Current.JumpListHidden);
    }

    [Fact]
    public void Damaged_file_is_kept_and_replaced_by_defaults()
    {
        var path = _temp.File("settings.json", "{ \"WindowWidth\": 12");

        using (var store = Open(@"C:\Users"))
        {
            Assert.Equal(new AppSettings().WindowWidth, store.Current.WindowWidth);
            Assert.Equal([Folder(@"C:\Users")], store.Pins);
        }

        Assert.Equal("{ \"WindowWidth\": 12", File.ReadAllText(path + ".bad"));
        using var again = Open();
        Assert.Equal([Folder(@"C:\Users")], again.Pins);
    }

    [Fact]
    public void Failed_write_keeps_the_old_file()
    {
        using (var store = Open())
            store.Update(s => s with { WindowWidth = 1 });
        var path = Path.Combine(_temp.Path, "settings.json");
        var before = File.ReadAllText(path);

        using (var store = Open())
        {
            using var locked = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None);
            store.Update(s => s with { WindowWidth = 2 });
            store.Dispose();
        }

        Assert.Equal(before, File.ReadAllText(path));
    }

    [Fact]
    public void Oldest_views_are_dropped()
    {
        using (var store = Open())
        {
            for (var i = 0; i < 1001; i++)
                store.Remember(Folder($@"C:\{i}"), FolderView.Default with { Mode = FolderViewMode.List });
            store.Remember(Folder(@"C:\1"), FolderView.Default with { Mode = FolderViewMode.Tiles });
        }

        using var second = Open();
        Assert.Equal(FolderViewMode.Details, second.ViewOf(Folder(@"C:\0")).Mode);
        Assert.Equal(FolderViewMode.Tiles, second.ViewOf(Folder(@"C:\1")).Mode);
    }

    [Theory]
    [InlineData(1, "x", "axbc")]
    [InlineData(0, "xy", "xyabc")]
    [InlineData(3, "x", "abcx")]
    [InlineData(3, "a", "bca")]
    [InlineData(0, "c", "cab")]
    [InlineData(1, "ca", "cab")]
    [InlineData(2, "xbx", "axbc")]
    [InlineData(1, "b", "abc")]
    [InlineData(2, "b", "abc")]
    public void Folders_are_pinned_at_a_position(int index, string folders, string expected)
    {
        IReadOnlyList<FolderLocation> All(string names) => [.. names.Select(n => Folder($@"C:\{n}"))];
        using var store = Open(@"C:\a", @"C:\b", @"C:\c");
        var changes = 0;
        store.PinsChanged += () => changes++;

        store.PinAt(index, All(folders));

        Assert.Equal(All(expected), store.Pins);
        Assert.Equal(expected == "abc" ? 0 : 1, changes);
    }

    [Fact]
    public void Pinning_several_folders_keeps_existing_pins_in_place()
    {
        using var store = Open(@"C:\a", @"C:\b");

        store.Pin([Folder(@"C:\x"), Folder(@"C:\A")]);
        Assert.Equal([Folder(@"C:\a"), Folder(@"C:\b"), Folder(@"C:\x")], store.Pins);

        store.Unpin([Folder(@"C:\a"), Folder(@"C:\x")]);
        Assert.Equal([Folder(@"C:\b")], store.Pins);
    }

    [Fact]
    public void Tells_about_changes()
    {
        using var store = Open();
        var (settings, pins) = (0, 0);
        store.Changed += () => settings++;
        store.PinsChanged += () => pins++;

        store.Update(s => s with { ShowExtensions = false });
        store.Update(s => s with { ShowExtensions = false });
        store.Pin(Folder(@"C:\Users"));
        store.Pin(Folder(@"c:\users"));

        Assert.Equal((1, 1), (settings, pins));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{ \"HookRepositories\": null, \"Unknown\": 1 }")]
    public void Entries_an_earlier_version_did_not_have_get_their_defaults(string content)
    {
        _temp.File("settings.json", content);

        using var store = Open(@"C:\Users");

        Assert.Equal(new AppSettings() with { Pins = store.Current.Pins, HookRepositories = store.Current.HookRepositories, JumpListHidden = store.Current.JumpListHidden }, store.Current);
        Assert.True(store.Current.ShowJumpList);
        Assert.Empty(store.Current.JumpListHidden);
        Assert.Equal([Folder(@"C:\Users")], store.Pins);
        Assert.False(store.AreHooksApproved("X"));
        store.ApproveHooks("X", true);
        Assert.True(store.AreHooksApproved("X"));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{ \"ShowHiddenItems\": true, \"ShowHiddenItems\": true }")]
    [InlineData("{ \"RepositoryView\": \"Other\" }")]
    public void Senseless_file_is_replaced_by_defaults(string content)
    {
        _temp.File("settings.json", content);
        _temp.File("views.json", "{ \"Views\": [null, {}, { \"Address\": \"C:\\\\\", \"View\": {} }] }");

        using var store = Open();

        Assert.False(store.Current.ShowHiddenItems);
        Assert.Equal(FolderView.Default, store.ViewOf(Folder(@"C:\")));
    }
}
