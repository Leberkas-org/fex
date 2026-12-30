using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Fex.App.Tabs;
using Fex.App.Windows;
using Fex.Core.Sessions;
using Fex.Core.Settings;
using static Fex.App.Tests.TestShell;

namespace Fex.App.Tests.Windows;

/// <summary>What comes back after a restart, and what does not.</summary>
public sealed class SessionTests : IDisposable
{
    private const RawInputModifiers Ctrl = RawInputModifiers.Control;

    private readonly TestShell _shell = new();

    public void Dispose() => _shell.Dispose();

    private IReadOnlyList<ExplorerWindow> Windows => _shell.Services.Windows.All;

    /// <summary>A window with a tab for each folder. The first one is active.</summary>
    private async Task<ExplorerWindow> OpenTabs(params string[] names)
    {
        var window = await _shell.Open(_shell.Temp.Folder(names[0]));
        foreach (var name in names.Skip(1))
            window.Tabs.Add(_shell.Services.OpenTab(_shell.Temp.Folder(name)), activate: false);
        await WaitFor(() => window.Tabs.All.All(t => !t.IsLoading));
        return window;
    }

    /// <summary>All windows from front to back, with the active tab in brackets.</summary>
    private string Shown() => string.Join(" | ", Windows.Select(w => string.Join(' ', w.Tabs.All.Select(
        t => t == w.Tabs.Active ? $"[{t.Location.DisplayName}]" : t.Location.DisplayName))));

    private void CloseAll()
    {
        foreach (var window in Windows.ToList())
            window.Close();
    }

    private async Task<string> AfterRestart(bool crash = false, params string[] arguments)
    {
        _shell.Restart(crash);
        _shell.Services.Windows.Launch(arguments);
        await WaitFor(() => Windows.All(w => !w.Tabs.Active!.IsLoading));
        return Shown();
    }

    private bool IsSaved(params string[] texts)
    {
        try
        {
            var content = File.ReadAllText(_shell.SessionFile);
            return texts.All(t => content.Contains(t, StringComparison.Ordinal));
        }
        catch (IOException)
        {
            return false;
        }
    }

    // Ending

    [AvaloniaFact]
    public async Task Closing_the_last_window_starts_no_tab_that_was_never_shown()
    {
        await OpenTabs("one", "two", "three", "four");
        CloseAll();
        Assert.Equal("[one] two three four", await AfterRestart());
        var tabs = Windows[0].Tabs.All.ToList();

        // The app ends before the window has put its tabs away.
        _shell.Services.Windows.LastClosed += _shell.Services.Dispose;
        Windows[0].Close();
        Assert.Equal([true, false, false, false], tabs.Select(t => t.HasOpened || t.IsLoading));
        _shell.Restart();
    }

    // Starting

    [AvaloniaFact]
    public void Start_without_a_session_shows_this_pc()
    {
        var window = _shell.Services.Windows.Launch([]);

        Assert.Same(window, Assert.Single(Windows));
        Assert.Equal("[This PC]", Shown());
    }

    [AvaloniaFact]
    public async Task Several_windows_return_in_their_order()
    {
        var one = await OpenTabs("1", "2", "3");
        one.Tabs.Activate(one.Tabs.All[1]);
        await OpenTabs("4", "5");
        Assert.Equal("[4] 5 | 1 [2] 3", Shown());

        _shell.Services.Session.Freeze();
        CloseAll();

        Assert.Equal("[4] 5 | 1 [2] 3", await AfterRestart());
        Assert.True(Windows[0].ShowActivated);
        Assert.False(Windows[1].ShowActivated);
    }

    [AvaloniaFact]
    public async Task Start_with_a_folder_opens_it_in_front_of_the_session()
    {
        (await OpenTabs("1", "2")).Close();
        var other = _shell.Temp.Folder("other");

        Assert.Equal("[other] | [1] 2", await AfterRestart(arguments: other.Path));
        Assert.False(Windows[1].ShowActivated);
        Assert.True(Windows[0].ShowActivated);
    }

    [AvaloniaFact]
    public async Task Launch_while_windows_are_open_restores_nothing()
    {
        (await OpenTabs("1", "2")).Close();
        await AfterRestart();

        _shell.Services.Windows.Launch([]);
        Assert.Equal("[This PC] | [1] 2", Shown());
        _shell.Services.Windows.Launch([_shell.Temp.Folder("other").Path]);
        Assert.Equal("[other] | [This PC] | [1] 2", Shown());
    }

    [AvaloniaFact]
    public async Task Launch_while_no_window_is_open_counts_as_a_start()
    {
        (await OpenTabs("1", "2")).Close();
        Assert.Empty(Windows);

        _shell.Services.Windows.Launch([]);
        Assert.Equal("[1] 2", Shown());

        // Changes count again.
        Windows[0].Tabs.Activate(Windows[0].Tabs.All[1]);
        await WaitFor(() => IsSaved("\"ActiveTab\": 1"), "saved");
    }

    // Remembering and forgetting

    [AvaloniaFact]
    public async Task Closing_the_last_window_keeps_its_tabs()
    {
        (await OpenTabs("1", "2", "3")).Close();

        Assert.Equal("[1] 2 3", await AfterRestart());
    }

    [AvaloniaFact]
    public async Task Closing_the_last_tab_starts_fresh()
    {
        var window = await OpenTabs("1");
        await WaitFor(() => IsSaved(@"\\1"), "saved");

        window.KeyPress(Key.W, Ctrl, PhysicalKey.None, null);

        Assert.Empty(Windows);
        Assert.Equal("[This PC]", await AfterRestart());
    }

    [AvaloniaFact]
    public async Task Closing_one_of_several_windows_forgets_it()
    {
        var one = await OpenTabs("1", "2");
        var two = await OpenTabs("3", "4");

        one.Close();
        two.Close();

        Assert.Equal("[3] 4", await AfterRestart());
    }

    [AvaloniaFact]
    public async Task Closing_one_of_several_tabs_forgets_it()
    {
        var window = await OpenTabs("1", "2", "3");

        window.Press(Key.W, Ctrl);
        window.Close();

        Assert.Equal("[2] 3", await AfterRestart());
    }

    [AvaloniaFact]
    public async Task All_windows_return_after_windows_ends_the_session()
    {
        await OpenTabs("1", "2");
        await OpenTabs("3");
        await OpenTabs("4");

        // Avalonia tells about it first and then closes all windows, the first one first.
        _shell.Services.Session.Freeze();
        foreach (var window in Windows.Reverse().ToList())
            window.Close();

        Assert.Equal("[4] | [3] | [1] 2", await AfterRestart());
    }

    [AvaloniaFact]
    public async Task Every_change_is_saved_while_the_app_runs()
    {
        var window = await OpenTabs("1", "2");
        await WaitFor(() => IsSaved(@"\\1""", @"\\2""", "\"ActiveTab\": 0"), "added tabs");

        window.Tabs.Activate(window.Tabs.All[1]);
        await WaitFor(() => IsSaved("\"ActiveTab\": 1"), "active tab");

        // A tab in the background, too.
        window.Tabs.All[0].Navigate(_shell.Temp.Folder("elsewhere"));
        await WaitFor(() => IsSaved(@"\\elsewhere"""), "navigation");

        window.Tabs.Move(window.Tabs.All[0], 1);
        await WaitFor(() => IsSaved("\"ActiveTab\": 0"), "order of the tabs");

        window.Position = new PixelPoint(123, 45);
        await WaitFor(() => IsSaved("\"X\": 123", "\"Y\": 45"), "position");
        (window.Width, window.Height) = (777, 555);
        await WaitFor(() => IsSaved("\"Width\": 777", "\"Height\": 555"), "size");
        window.WindowState = WindowState.Maximized;
        await WaitFor(() => IsSaved("\"IsMaximized\": true", "\"X\": 123"), "maximized");

        await OpenTabs("3");
        await WaitFor(() => IsSaved(@"\\3"""), "new window");
        Assert.Equal("[3] | [2] elsewhere", await AfterRestart(crash: true));
    }

    [AvaloniaFact]
    public async Task Dragged_tab_is_never_missing()
    {
        var window = await OpenTabs("1", "2");
        var tab = window.Tabs.All[1];
        var start = window.Strip.Items.ElementAt(1).PointToScreen(new Point(30, 15));
        var drag = new TabDrag(_shell.Services.Windows, window, tab, start, new Point(30, 15));

        drag.Move(new PixelPoint(600, 700));
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(_shell.Services.Windows.Capture(), w => w.Tabs.Contains(tab.Location));
        for (var i = 0; i < 80; i++)
        {
            drag.Move(new PixelPoint(600 + i, 700));
            Dispatcher.UIThread.RunJobs();
            if (File.Exists(_shell.SessionFile) && !IsSaved(@"\\1""", @"\\2"""))
                Assert.Fail("saved without the dragged tab");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(IsSaved(@"\\1""", @"\\2"""));
        drag.Cancel();
        Assert.Single(Windows);
        window.Close();
        Assert.Equal("1 [2]", await AfterRestart());
    }

    // Tabs

    [AvaloniaFact]
    public async Task Background_tabs_read_their_folder_when_they_are_shown()
    {
        var names = Enumerable.Range(1, 20).Select(i => $"{i}").ToArray();
        (await OpenTabs(names)).Close();
        _shell.Temp.File(@"7\inside");

        Assert.Equal("[1] " + string.Join(' ', names.Skip(1)), await AfterRestart());
        var window = Windows[0];
        var tab = window.Tabs.All[6];
        _shell.Services.Settings.Update(s => s with { ShowExtensions = !s.ShowExtensions });
        _shell.Services.Settings.Remember(tab.Location, FolderView.Default with { Mode = FolderViewMode.List });
        await WaitFor(() => true);

        // The navigation pane reads the other pages. Icons must not be asked for either, as that can wake a disk.
        Assert.Equal([_shell.Temp.Location.Child("1")], _shell.Reader.All.OfType<Fex.Core.Navigation.FolderLocation>().Distinct());
        Assert.False(tab.HasOpened);
        Assert.DoesNotContain("7", Fex.App.Navigation.AddressBar.IconItem(tab.Location, tab.HasOpened).Path);

        window.Tabs.Activate(tab);
        await ShowsItems(window, "inside");
        Assert.Equal(FolderViewMode.List, tab.View.Mode);
        window.Tabs.Activate(window.Tabs.All[0]);
        window.Tabs.Activate(tab);
        await WaitFor(() => true);
        Assert.Single(_shell.Reader.All, tab.Location);

        // Those that were never shown return again.
        window.Close();
        Assert.Equal("1 2 3 4 5 6 [7] " + string.Join(' ', names.Skip(7)), await AfterRestart());
    }

    [AvaloniaFact]
    public async Task Tab_the_user_opens_in_the_background_loads_at_once()
    {
        _shell.Temp.Folder("2");
        _shell.Temp.File(@"2\inside");
        var window = await OpenTabs("1", "2");

        await WaitFor(() => window.Tabs.All[1].Items.Count == 1, "items in the background");
        Assert.Same(window.Tabs.All[0], window.Tabs.Active);
    }

    [AvaloniaFact]
    public async Task Closing_the_active_tab_opens_the_next_one()
    {
        (await OpenTabs("1", "2")).Close();
        _shell.Temp.File(@"2\inside");
        await AfterRestart();

        Windows[0].Press(Key.W, Ctrl);

        await ShowsItems(Windows[0], "inside");
    }

    [AvaloniaFact]
    public async Task Unreachable_tab_keeps_its_folder_and_can_try_again()
    {
        (await OpenTabs("1", "2")).Close();
        var path = Path.Combine(_shell.Temp.Path, "1");
        Directory.Delete(path);

        Assert.Equal("[1] 2", await AfterRestart());
        var window = Windows[0];
        Assert.Contains("1", window.FilePane.UnreachableText);
        Assert.Null(window.ErrorText);

        // Still there after another restart.
        window.Close();
        Assert.Equal("[1] 2", await AfterRestart());
        window = Windows[0];
        var retry = window.FilePane.Retry;
        await WaitFor(() => window.FilePane.UnreachableText is not null, "message");
        Assert.Equal("Try again", Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(retry).GetName());
        Assert.True(retry.IsEffectivelyEnabled && retry.IsTabStop);

        // In vain at first, then with the folder back. Other tabs hide the message.
        Assert.True(retry.Focus());
        window.Press(Key.Enter);
        await WaitFor(() => window.FilePane.UnreachableText is not null, "message again");
        window.Tabs.Activate(window.Tabs.All[1]);
        Assert.Null(window.FilePane.UnreachableText);
        window.Tabs.Activate(window.Tabs.All[0]);
        Assert.NotNull(window.FilePane.UnreachableText);

        _shell.Temp.Folder("1");
        _shell.Temp.File(@"1\inside");
        Assert.True(retry.Focus());
        window.Press(Key.Enter);
        await ShowsItems(window, "inside");
        Assert.Null(window.FilePane.UnreachableText);
        Assert.True(window.List.IsFocused);
    }

    // Placement

    [AvaloniaTheory]
    [InlineData(WindowState.Normal, false)]
    [InlineData(WindowState.Maximized, true)]
    [InlineData(WindowState.Minimized, false)]
    [InlineData(WindowState.FullScreen, false)]
    public async Task Placement_returns(WindowState state, bool isMaximized)
    {
        var window = await OpenTabs("1");
        window.Position = new PixelPoint(200, 100);
        (window.Width, window.Height) = (800, 500);
        var expected = new WindowPlacement(200, 100, 800, 500, false);
        await WaitFor(() => window.Placement == expected, "tracked");
        window.WindowState = state;
        await WaitFor(() => true);
        window.Close();

        await AfterRestart();

        window = Windows[0];
        Assert.Equal(expected with { IsMaximized = isMaximized }, window.Placement);
        Assert.Equal(isMaximized ? WindowState.Maximized : WindowState.Normal, window.WindowState);
        if (!isMaximized)
            Assert.Equal((new PixelPoint(200, 100), new Size(800, 500)), (window.Position, window.Bounds.Size));
    }

    [AvaloniaFact]
    public async Task Full_screen_returns_to_the_state_before_it()
    {
        var window = await OpenTabs("1");
        window.WindowState = WindowState.Maximized;
        await WaitFor(() => window.Placement.IsMaximized, "maximized");
        window.Press(Key.F11);
        Assert.Equal(WindowState.FullScreen, window.WindowState);
        window.Close();

        await AfterRestart();

        Assert.Equal(WindowState.Maximized, Windows[0].WindowState);
    }

    // The main display, one to the left of it with a scaling of 150 %, and one that is not connected.
    [Theory]
    [InlineData(100, 100, 800, 600, 100, 100, 800, 600)]
    [InlineData(-8, -8, 800, 600, -8, -8, 800, 600)]
    [InlineData(1800, 900, 800, 600, 1800, 900, 800, 600)]
    [InlineData(-1500, 200, 800, 600, -1500, 200, 800, 600)]
    [InlineData(2500, 300, 800, 600, 1120, 300, 800, 600)]
    [InlineData(2500, 300, 3000, 2000, 0, 0, 1920, 1040)]
    [InlineData(300, 1200, 800, 600, 300, 440, 800, 600)]
    [InlineData(300, -500, 800, 600, 300, 0, 800, 600)]
    [InlineData(-9000, 0, 2000, 600, -2880, 0, 1920, 600)]
    [InlineData(100, 100, 0, 0, 100, 100, 480, 320)]
    public void Windows_move_to_a_display_that_is_connected(
        int x, int y, double width, double height, int newX, int newY, double newWidth, double newHeight)
    {
        Display[] displays = [new(new PixelRect(0, 0, 1920, 1040), 1), new(new PixelRect(-2880, 0, 2880, 1560), 1.5)];

        var fitted = WindowPlacements.Fit(new WindowPlacement(x, y, width, height, true), displays, new Size(480, 320));

        Assert.Equal(new WindowPlacement(newX, newY, newWidth, newHeight, true), fitted);
    }
}
