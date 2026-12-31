using Akka.TestKit.Xunit;
using Fex.Core.Files;
using Fex.Core.Navigation;
using Fex.Core.Settings;
using Fex.Core.Tabs;
using Fex.Core.Tests.Files;

namespace Fex.Core.Tests.Tabs;

/// <summary>A tab on real folders, with changes made behind its back.</summary>
public sealed class LiveFolderTests : TestKit
{
    private readonly TempFolder _temp = new();
    private readonly TempFolder _settingsFolder = new();
    private readonly SettingsStore _settings;
    private readonly TabService _tabs;

    public LiveFolderTests()
        : base("akka.loglevel = WARNING, akka.test.single-expect-default = 30s")
    {
        _settings = new SettingsStore(_settingsFolder.Path, () => [_temp.Path]);
        _tabs = new TabService(Sys, new TabServices(
            new LocationReader(new DiskFolderReader(), new SystemDrives(), _settings, DefaultPins.None),
            new ItemArranger(ItemArrangerTests.Names, new ItemArrangerTests.ExtensionNames()),
            new DeviceThreads(),
            new SystemDrives(),
            _settings,
            _ => FolderSort.Default));
    }

    protected override void AfterAll()
    {
        base.AfterAll();
        _settings.Dispose();
        _settingsFolder.Dispose();
        _temp.Dispose();
    }

    private async Task<ITabSession> Open(Location location)
    {
        var tab = _tabs.Open(location, false, e => TestActor.Tell(e, TestActor));
        await FishForMessageAsync(m => m is TabEvent.Items { IsComplete: true }, TimeSpan.FromSeconds(30));
        return tab;
    }

    private async Task<TabEvent.Items> Shows(params string[] names) =>
        (TabEvent.Items)await FishForMessageAsync(
            m => m is TabEvent.Items items && items.Shown.Select(i => i.Name).SequenceEqual(names),
            TimeSpan.FromSeconds(30));

    [Fact]
    public async Task Created_and_deleted_files()
    {
        _temp.File("b");
        using var tab = await Open(_temp.Location);

        _temp.File("a", "123");
        Assert.Equal(3, (await Shows("a", "b")).Shown[0].Size);

        File.Delete(Path.Combine(_temp.Path, "b"));
        await Shows("a");
    }

    [Fact]
    public async Task Renamed_file_is_reported_as_renamed()
    {
        var path = _temp.File("a");
        using var tab = await Open(_temp.Location);

        File.Move(path, path + "2");

        Assert.Equal("a2", (await Shows("a2")).Renamed["a"]);
    }

    [Fact]
    public async Task Too_many_changes_lead_to_the_right_result()
    {
        using var tab = await Open(_temp.Location);

        for (var i = 0; i < 3000; i++)
            _temp.File($"{i}");

        await FishForMessageAsync(m => m is TabEvent.Items { Shown.Count: 3000 }, TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task Deleted_folder_leads_to_the_nearest_existing_parent()
    {
        var parent = _temp.Folder("parent");
        var open = _temp.Folder(@"parent\child\open");
        using var tab = await Open(open);

        Directory.Delete(parent.Path, recursive: true);

        var navigated = (TabEvent.Navigated)await FishForMessageAsync(
            m => m is TabEvent.Navigated, TimeSpan.FromSeconds(30));
        Assert.Equal(_temp.Location, navigated.Location);
        Assert.False(navigated.CanGoBack);
    }

    [Fact]
    public async Task This_pc_lists_drives_with_their_capacity()
    {
        using var tab = _tabs.Open(Location.ThisPc, false, e => TestActor.Tell(e, TestActor));

        await FishForMessageAsync(
            m => m is TabEvent.Items items
                && items.Shown.OfType<DriveItem>().Any(d => d is { Name: "C:", IsReady: true, Total: > 0 }),
            TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task Quick_access_follows_the_pins()
    {
        using var tab = await Open(Location.QuickAccess);
        var folder = _temp.Folder("Extra");

        _settings.Pin(folder);

        await Shows([.. new[] { _temp.Location.DisplayName, "Extra" }.Order(ItemArrangerTests.Names)]);
    }
}
