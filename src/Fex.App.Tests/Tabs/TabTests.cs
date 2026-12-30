using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Fex.App.Tabs;
using Fex.App.Windows;
using static Fex.App.Tests.TestShell;
using Location = Fex.Core.Navigation.Location;

namespace Fex.App.Tests.Tabs;

public sealed class TabTests : IDisposable
{
    private const RawInputModifiers Ctrl = RawInputModifiers.Control;

    private readonly TestShell _shell = new();

    public void Dispose() => _shell.Dispose();

    /// <summary>A window with tabs for the folders "1", "2" and so on.</summary>
    private async Task<ExplorerWindow> OpenTabs(int count, PixelPoint position = default)
    {
        var window = await _shell.Open(_shell.Temp.Folder("1"));
        for (var i = 2; i <= count; i++)
            window.Tabs.Add(_shell.Services.OpenTab(_shell.Temp.Folder($"{i}")), activate: false);
        window.Position = position;
        await WaitFor(() => window.Tabs.All.All(t => !t.IsLoading));
        return window;
    }

    private static string Names(ExplorerWindow window) => string.Join(' ', window.Tabs.All.Select(t => t.Location.DisplayName));

    private static Point At(ExplorerWindow window, int index, double x = 60) =>
        window.Strip.Items.ElementAt(index).TranslatePoint(new Point(x, 15), window)!.Value;

    private static PixelPoint OnScreen(ExplorerWindow window, int index) =>
        window.Strip.Items.ElementAt(index).PointToScreen(new Point(30, 15));

    private TabDrag StartDrag(ExplorerWindow window, int index) =>
        new(_shell.Services.Windows, window, window.Tabs.All[index], OnScreen(window, index), new Point(30, 15));

    [AvaloniaFact]
    public async Task Opening_switching_and_closing()
    {
        var window = await OpenTabs(3);

        window.Press(Key.T, Ctrl);
        Assert.Equal("1", window.Tabs.Active!.Location.DisplayName);
        Assert.Equal(4, window.Tabs.All.Count);
        await WaitFor(() => true);

        window.Click(At(window, 1));
        Assert.Equal("2", window.Tabs.Active.Location.DisplayName);
        window.Press(Key.Tab, Ctrl);
        Assert.Equal("3", window.Tabs.Active.Location.DisplayName);
        window.Press(Key.W, Ctrl);
        Assert.Equal("1 2 1", Names(window));
        Assert.Same(window.Tabs.All[2], window.Tabs.Active);
        await WaitFor(() => true);

        // The middle button closes a tab without switching to it.
        window.Click(At(window, 0), button: MouseButton.Middle);
        Assert.Equal("2 1", Names(window));
        Assert.Same(window.Tabs.All[1], window.Tabs.Active);
    }

    [AvaloniaFact]
    public async Task New_tab_shows_the_same_page()
    {
        foreach (var page in new Location[] { Location.ThisPc, Location.QuickAccess })
        {
            var window = await _shell.Open(page);
            window.Press(Key.T, Ctrl);
            await Loaded(window.Tabs.Active!, page);
            Assert.Same(window.Tabs.All[1], window.Tabs.Active);
        }
    }

    [AvaloniaFact]
    public async Task New_tab_starts_fresh()
    {
        var folder = _shell.Temp.Folder("1");
        _shell.Temp.File(@"1\a.txt");
        _shell.Temp.File(@"1\b.txt");
        var window = await _shell.Open();
        var first = window.Tabs.Active!;
        first.Navigate(folder);
        await Loaded(first, folder);
        first.SetFilter("a");
        await ShowsItems(window, "a.txt");
        window.Click("a.txt");

        window.Press(Key.T, Ctrl);

        var second = window.Tabs.Active!;
        Assert.NotSame(first, second);
        await Loaded(second, folder);
        await ShowsItems(window, "a.txt", "b.txt");
        Assert.Equal((false, "", 0), (second.CanGoBack, second.Filter, second.Selection.Count));
        Assert.Equal((true, "a", 1), (first.CanGoBack, first.Filter, first.Selection.Count));
    }

    [AvaloniaFact]
    public async Task New_tab_for_a_deleted_folder_shows_this_pc_and_an_error()
    {
        var window = await OpenTabs(1);

        // The first tab must not leave the folder before the new one is opened.
        Directory.Delete(_shell.Temp.Folder("1").Path);
        window.Tabs.Add(_shell.Services.OpenTab(window.Tabs.Active!.Location));

        await Loaded(window.Tabs.Active!, Location.ThisPc);
        await WaitFor(() => window.ErrorText is not null, "an error");
        Assert.Contains("1'", window.ErrorText);
    }

    [AvaloniaFact]
    public async Task Closing_the_last_tab_closes_the_window()
    {
        var closed = false;
        _shell.Services.Windows.LastClosed += () => closed = true;
        var window = await OpenTabs(1);

        // Only pressed: the window is gone before the key is released.
        window.KeyPress(Key.W, Ctrl, PhysicalKey.None, null);

        Assert.False(window.IsVisible);
        Assert.True(closed);
    }

    [AvaloniaFact]
    public async Task Middle_click_opens_a_folder_in_a_background_tab()
    {
        _shell.Temp.Folder("sub");
        var window = await _shell.Open();
        var active = window.Tabs.Active;

        window.Click("sub", button: MouseButton.Middle);

        Assert.Same(active, window.Tabs.Active);
        await WaitFor(() => window.Tabs.All.Count == 2 && window.Tabs.All[1].Location.DisplayName == "sub");
    }

    [AvaloniaFact]
    public async Task Tabs_change_places_while_they_are_dragged()
    {
        var window = await OpenTabs(3);
        var (from, to) = (At(window, 0), At(window, 1));

        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("2 1 3", Names(window));

        window.MouseUp(to, MouseButton.Left);
        Assert.Equal("2 1 3", Names(window));
        Assert.Equal("1", window.Tabs.Active!.Location.DisplayName);
        Assert.Single(_shell.Services.Windows.All);
    }

    [AvaloniaFact]
    public async Task Escape_during_a_drag_restores_the_order()
    {
        var window = await OpenTabs(3);
        var to = At(window, 2);

        window.MouseDown(At(window, 0), MouseButton.Left);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("2 3 1", Names(window));
        window.Press(Key.Escape);

        Assert.Equal("1 2 3", Names(window));
    }

    [AvaloniaFact]
    public async Task Pulling_a_tab_out_makes_a_window_that_follows_the_pointer()
    {
        var window = await OpenTabs(2);
        var tab = window.Tabs.All[1];
        var drag = StartDrag(window, 1);

        drag.Move(new PixelPoint(600, 700));
        var pulled = _shell.Services.Windows.All.Single(w => w != window);
        var first = pulled.Position;
        drag.Move(new PixelPoint(650, 730));
        drag.Drop();

        Assert.Equal(first + new PixelPoint(50, 30), pulled.Position);
        Assert.Same(tab, Assert.Single(pulled.Tabs.All));
        Assert.Equal("1", Names(window));
    }

    [AvaloniaFact]
    public async Task Dragging_the_only_tab_moves_the_window()
    {
        var window = await OpenTabs(1, new PixelPoint(100, 100));
        var drag = StartDrag(window, 0);

        drag.Move(OnScreen(window, 0) + new PixelPoint(40, 200));
        drag.Drop();

        Assert.Equal(new PixelPoint(140, 300), window.Position);
        Assert.Same(window, Assert.Single(_shell.Services.Windows.All));
    }

    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public async Task Merging_into_another_window(double targetScaling)
    {
        var source = await OpenTabs(1);
        var target = await OpenTabs(3, new PixelPoint(3000, 0));
        target.SetRenderScaling(targetScaling);
        await WaitFor(() => target.RenderScaling == targetScaling);
        var moved = source.Tabs.All[0];
        var drag = StartDrag(source, 0);

        // Between the first and the second tab.
        drag.Move(target.Strip.Items.ElementAt(1).PointToScreen(new Point(5, 15)));
        Assert.Equal(1, target.Strip.MarkerIndex);
        Assert.Equal(3, target.Tabs.All.Count);
        drag.Drop();

        Assert.Same(moved, target.Tabs.All[1]);
        Assert.Same(moved, target.Tabs.Active);
        Assert.Null(target.Strip.MarkerIndex);
        Assert.Same(target, Assert.Single(_shell.Services.Windows.All));
    }

    [AvaloniaFact]
    public async Task Cancelling_after_pulling_out_puts_the_tab_back()
    {
        var window = await OpenTabs(3);
        var tab = window.Tabs.All[1];
        var drag = StartDrag(window, 1);
        drag.Move(new PixelPoint(600, 700));
        Assert.Equal(2, _shell.Services.Windows.All.Count);

        drag.Cancel();

        Assert.Equal("1 2 3", Names(window));
        Assert.Same(tab, window.Tabs.Active);
        Assert.Same(window, Assert.Single(_shell.Services.Windows.All));
    }

    [AvaloniaFact]
    public async Task Moved_tab_keeps_its_state()
    {
        for (var i = 0; i < 300; i++)
            _shell.Temp.File($"{i:000}");
        var sub = _shell.Temp.Folder("sub");
        var window = await _shell.Open(sub);
        var tab = window.Tabs.Active!;
        tab.Navigate(_shell.Folder);
        await Loaded(tab, _shell.Folder);
        await WaitFor(() => tab.Items.Count == 301);
        window.Tabs.Add(_shell.Services.OpenTab(sub), activate: false);
        window.List.Offset = new Vector(0, 2800);
        window.Click("105");

        var drag = StartDrag(window, 0);
        drag.Move(new PixelPoint(600, 700));
        drag.Drop();
        var pulled = _shell.Services.Windows.All.Single(w => w != window);
        await WaitFor(() => pulled.List.Bounds.Height > 0);

        Assert.Same(tab, pulled.Tabs.Active);
        Assert.Equal("105", pulled.Selected());
        Assert.Equal(2800, pulled.List.Offset.Y);
        Assert.True(tab.CanGoBack);

        // It still follows the folder.
        _shell.Temp.File("300");
        await WaitFor(() => tab.Items.Count == 302);
    }
}
