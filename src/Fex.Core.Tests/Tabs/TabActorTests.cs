using System.Collections.Concurrent;
using Akka.TestKit.Xunit;
using Fex.Core.Files;
using Fex.Core.Navigation;
using Fex.Core.Tabs;
using Fex.Core.Tests.Files;

namespace Fex.Core.Tests.Tabs;

/// <summary>Navigation against a scripted reader. Locations are never touched on disk, except by the watcher.</summary>
public sealed class TabActorTests : TestKit
{
    private readonly FakeReader _reader = new();
    private readonly TempFolder _temp = new();
    private readonly TabService _tabs;

    public TabActorTests()
        : base("akka.loglevel = WARNING, akka.test.single-expect-default = 30s")
    {
        _tabs = new TabService(Sys, new TabServices(
            _reader,
            new ItemArranger(ItemArrangerTests.Names, new ItemArrangerTests.ExtensionNames()),
            new DeviceThreads(),
            new SystemDrives(),
            new NoPins(),
            _ => FolderSort.Default));
    }

    protected override void AfterAll()
    {
        _reader.Dispose();
        base.AfterAll();
        _temp.Dispose();
    }

    private ITabSession Open(Location location) => _tabs.Open(location, false, e => TestActor.Tell(e, TestActor));

    /// <summary>Skips other events.</summary>
    private async Task<T> Next<T>(Func<T, bool>? match = null)
        where T : TabEvent =>
        (T)await FishForMessageAsync(m => m is T e && (match is null || match(e)), TimeSpan.FromSeconds(30));

    private async Task<TabEvent.Navigated> Arrive(Location location)
    {
        var navigated = await Next<TabEvent.Navigated>();
        Assert.Equal(location, navigated.Location);
        await Next<TabEvent.Items>(i => i.IsComplete);
        return navigated;
    }

    private FolderLocation Folder(string name, params string[] files)
    {
        var folder = _temp.Folder(name);
        _reader.Add(folder, files);
        return folder;
    }

    [Fact]
    public async Task Back_and_forward_restore_the_view()
    {
        var (a, b) = (Folder("a", "1.txt"), Folder("b", "2.txt"));
        using var tab = Open(a);
        var first = await Arrive(a);
        Assert.False(first.CanGoBack || first.CanGoForward);

        var leavingA = new TabViewState(["1.txt"], "1.txt", 40);
        tab.Send(new TabCommand.Navigate(b, leavingA));
        var second = await Arrive(b);
        Assert.True(second is { CanGoBack: true, CanGoForward: false });

        var leavingB = TabViewState.Select("2.txt");
        tab.Send(new TabCommand.GoBack(leavingB));
        var back = await Arrive(a);
        Assert.Same(leavingA, back.Restore);
        Assert.True(back is { CanGoBack: false, CanGoForward: true });

        tab.Send(new TabCommand.GoForward(leavingA));
        var forward = await Arrive(b);
        Assert.Same(leavingB, forward.Restore);
    }

    [Fact]
    public async Task New_navigation_clears_the_forward_history()
    {
        var (a, b, c) = (Folder("a"), Folder("b"), Folder("c"));
        using var tab = Open(a);
        await Arrive(a);
        tab.Send(new TabCommand.Navigate(b, TabViewState.Empty));
        await Arrive(b);
        tab.Send(new TabCommand.GoBack(TabViewState.Empty));
        await Arrive(a);

        tab.Send(new TabCommand.Navigate(c, TabViewState.Empty));

        Assert.True(await Arrive(c) is { CanGoBack: true, CanGoForward: false });
    }

    [Fact]
    public async Task Up_selects_the_folder_just_left()
    {
        var child = Folder("child");
        _reader.Add(_temp.Location, "child");
        using var tab = Open(child);
        await Arrive(child);

        tab.Send(new TabCommand.GoUp(TabViewState.Empty));

        Assert.Equal(["child"], (await Arrive(_temp.Location)).Restore.Selected);
    }

    [Fact]
    public async Task Up_from_a_drive_leads_to_this_pc()
    {
        var drive = LocationParser.FromPath(@"C:\");
        _reader.Add(drive);
        _reader.Add(Location.ThisPc, "C:");
        using var tab = Open(drive);
        await Arrive(drive);

        tab.Send(new TabCommand.GoUp(TabViewState.Empty));

        await Arrive(Location.ThisPc);
    }

    [Fact]
    public async Task Failed_navigation_keeps_the_tab_and_its_history()
    {
        var a = Folder("a", "1.txt");
        var missing = _temp.Location.Child("missing");
        using var tab = Open(a);
        await Arrive(a);

        tab.Send(new TabCommand.Navigate(missing, TabViewState.Empty));

        var failed = await Next<TabEvent.Failed>();
        Assert.Equal(missing, failed.Location);
        await Next<TabEvent.Idle>();
        tab.Send(new TabCommand.GoBack(TabViewState.Empty));
        await ExpectNoMsgAsync(TimeSpan.FromMilliseconds(200));
    }

    [Fact]
    public async Task Tab_that_cannot_open_its_first_location_shows_this_pc()
    {
        _reader.Add(Location.ThisPc, "C:");
        using var tab = Open(_temp.Location.Child("missing"));

        await Next<TabEvent.Failed>();
        await Arrive(Location.ThisPc);
    }

    private ITabSession OpenRestored(Location location) =>
        _tabs.Open(location, false, e => TestActor.Tell(e, TestActor), keepLocation: true);

    [Fact]
    public async Task Restored_tab_stays_where_it_was_until_a_retry_succeeds()
    {
        var gone = _temp.Folder("gone");
        using var tab = OpenRestored(gone);

        Assert.Equal(gone, (await Next<TabEvent.Failed>()).Location);
        await Next<TabEvent.Idle>();
        await ExpectNoMsgAsync(TimeSpan.FromMilliseconds(200));

        tab.Send(new TabCommand.Refresh());
        Assert.Equal(gone, (await Next<TabEvent.Loading>()).Pending);
        await Next<TabEvent.Failed>();
        await Next<TabEvent.Idle>();

        _reader.Add(gone, "x");
        tab.Send(new TabCommand.Refresh());
        Assert.False((await Arrive(gone)).CanGoBack);
    }

    [Fact]
    public async Task Restored_tab_stays_where_it_was_when_cancelled()
    {
        var slow = Folder("slow", "x");
        var gate = _reader.Block(slow);
        using var tab = OpenRestored(slow);
        await _reader.WaitForRead(slow);

        tab.Send(new TabCommand.Cancel());

        Assert.Equal(slow, (await Next<TabEvent.Failed>()).Location);
        await Next<TabEvent.Idle>();
        gate.Set();
        await ExpectNoMsgAsync(TimeSpan.FromMilliseconds(200));
    }

    [Fact]
    public async Task Restored_tab_that_is_not_open_can_go_elsewhere()
    {
        var gone = _temp.Folder("gone");
        _reader.Add(_temp.Location, "gone");
        using var tab = OpenRestored(gone);
        await Next<TabEvent.Idle>();

        // The last failure is about its own location again, which it still shows.
        tab.Send(new TabCommand.Navigate(_temp.Location.Child("missing"), TabViewState.Empty));
        await Next<TabEvent.Failed>(f => !f.Location.Equals(gone));
        Assert.Equal(gone, (await Next<TabEvent.Failed>()).Location);
        await Next<TabEvent.Idle>();

        tab.Send(new TabCommand.GoUp(TabViewState.Empty));
        Assert.Equal(["gone"], (await Arrive(_temp.Location)).Restore.Selected);
    }

    [Fact]
    public async Task Cancel_stays_at_the_previous_location()
    {
        var (a, slow) = (Folder("a"), Folder("slow", "x"));
        var gate = _reader.Block(slow);
        using var tab = Open(a);
        await Arrive(a);
        tab.Send(new TabCommand.Navigate(slow, TabViewState.Empty));
        await Next<TabEvent.Loading>(l => slow.Equals(l.Pending));
        await _reader.WaitForRead(slow);

        tab.Send(new TabCommand.Cancel());
        await Next<TabEvent.Idle>();
        gate.Set();

        await ExpectNoMsgAsync(TimeSpan.FromMilliseconds(300));
    }

    [Fact]
    public async Task Items_of_an_abandoned_folder_never_appear()
    {
        var (slow, b) = (Folder("slow", "old1", "old2"), Folder("b", "new"));
        var gate = _reader.Block(slow, afterItems: 1);
        using var tab = Open(slow);
        var partial = await Next<TabEvent.Items>();
        Assert.Equal(["old1"], partial.Shown.Select(i => i.Name));
        Assert.False(partial.IsComplete);

        tab.Send(new TabCommand.Navigate(b, TabViewState.Empty));
        gate.Set();

        await Next<TabEvent.Navigated>(n => n.Location.Equals(b));
        Assert.Equal(["new"], (await Next<TabEvent.Items>(i => i.IsComplete)).Shown.Select(i => i.Name));
        await ExpectNoMsgAsync(TimeSpan.FromMilliseconds(300));
    }

    [Fact]
    public async Task Unresponsive_location_does_not_affect_other_tabs()
    {
        var dead = LocationParser.FromPath(@"\\fex-test-not-a-server\share");
        _reader.Add(dead, "x");
        var gate = _reader.Block(dead);
        var threads = new DeviceThreads(threadsPerDevice: 2);
        var tabs = new TabService(Sys, new TabServices(
            _reader,
            new ItemArranger(ItemArrangerTests.Names, new ItemArrangerTests.ExtensionNames()),
            threads, new SystemDrives(), new NoPins(), _ => FolderSort.Default));

        // More blocked reads than the location may have threads.
        for (var i = 0; i < 5; i++)
            _ = threads.Run(dead, () => _reader.Read(dead, default).Count());
        await _reader.WaitForRead(dead);
        using var stuck = tabs.Open(dead, false, _ => { });
        var a = Folder("a", "1.txt");
        using var tab = tabs.Open(a, false, e => TestActor.Tell(e, TestActor));

        await Arrive(a);
        Assert.Equal(2, _reader.ReadsOf(dead));
        gate.Set();
    }

    [Fact]
    public async Task Sorting_and_filtering_apply_to_the_open_folder()
    {
        var a = Folder("a", "file10", "file2", "other");
        using var tab = Open(a);
        await Arrive(a);

        tab.Send(new TabCommand.Arrange(new Arrangement(new FolderSort(SortColumn.Name, true), "file", false)));

        Assert.Equal(["file10", "file2"], (await Next<TabEvent.Items>()).Shown.Select(i => i.Name));
    }

    [Fact]
    public async Task Refresh_shows_the_current_contents()
    {
        var a = Folder("a", "1", "2");
        using var tab = Open(a);
        await Arrive(a);
        _reader.Add(a, "2", "3");

        tab.Send(new TabCommand.Refresh());

        Assert.Equal(["2", "3"], (await Next<TabEvent.Items>()).Shown.Select(i => i.Name));
    }

    private sealed class NoPins : IPinnedFolders
    {
        public IReadOnlyList<FolderLocation> Pins => [];

        public event Action? PinsChanged
        {
            add { }
            remove { }
        }
    }

    private sealed class FakeReader : IFolderReader, IDisposable
    {
        private readonly ConcurrentDictionary<Location, string[]> _folders = new();
        private readonly ConcurrentDictionary<Location, (ManualResetEventSlim Gate, int AfterItems)> _gates = new();
        private readonly ConcurrentDictionary<Location, int> _reads = new();

        public void Add(Location location, params string[] names) => _folders[location] = names;

        public ManualResetEventSlim Block(Location location, int afterItems = 0)
        {
            var gate = new ManualResetEventSlim();
            _gates[location] = (gate, afterItems);
            return gate;
        }

        public int ReadsOf(Location location) => _reads.GetValueOrDefault(location);

        public async Task WaitForRead(Location location)
        {
            while (ReadsOf(location) == 0)
                await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        // Ignores cancellation, as a call stuck in Windows would.
        public IEnumerable<IReadOnlyList<FolderItem>> Read(Location location, CancellationToken cancellation)
        {
            _reads.AddOrUpdate(location, 1, (_, n) => n + 1);
            if (!_folders.TryGetValue(location, out var names))
                throw new FolderUnavailableException(UnavailableReason.NotFound, $"'{location}' could not be found.");

            for (var i = 0; i < names.Length; i++)
            {
                if (_gates.TryGetValue(location, out var gate) && gate.AfterItems == i)
                    gate.Gate.Wait();
                yield return [ItemArrangerTests.File(names[i])];
            }
        }

        public void Dispose()
        {
            foreach (var gate in _gates.Values)
                gate.Gate.Set();
        }
    }
}
