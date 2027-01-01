using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Fex.App.Appearance;
using Fex.App.Claude;
using Fex.App.StatusBar;
using Fex.App.Windows;
using Fex.Core.Claude;
using Fex.Core.Git;
using Fex.Core.Navigation;
using Fex.Core.StatusBar;
using static Fex.App.Tests.TestShell;
using Location = Fex.Core.Navigation.Location;

namespace Fex.App.Tests.Claude;

/// <summary>Sessions of Claude Code in the windows. A stand-in takes its place, so nothing is started.</summary>
public sealed class ClaudeTests : IDisposable
{
    private sealed record Entry(string Name, string Folder, string Status, bool IsBackground = true);

    private readonly TestShell _shell = new() { Programs = new("powershell.exe", @"C:\npm\claude.cmd") };

    public void Dispose() => _shell.Dispose();

    private ClaudeSessions Sessions => _shell.Services.Provider.GetService(typeof(ClaudeSessions)) as ClaudeSessions ?? throw new InvalidOperationException();

    /// <param name="sessions">With the status "waiting", "busy", "done", "idle" or "off".</param>
    private void Has(params Entry[] sessions) => _shell.ClaudeList = JsonSerializer.Serialize(sessions.Select(s => new Dictionary<string, object?>
    {
        ["pid"] = s.Status == "off" ? null : 1, ["id"] = s.IsBackground ? s.Name.ToLowerInvariant() : null, ["sessionId"] = s.Name, ["cwd"] = s.Folder,
        ["kind"] = s.IsBackground ? "background" : "interactive", ["name"] = s.Name, ["status"] = s.Status is "off" or "done" ? null : s.Status,
        ["state"] = s.Status == "done" ? "done" : null, ["waitingFor"] = s.Status == "waiting" ? "permission prompt" : null,
    }));

    private async Task Changes(params Entry[] sessions)
    {
        Has(sessions);
        var before = _shell.ClaudeRequests;
        Sessions.Refresh();
        await WaitFor(() => _shell.ClaudeRequests > before && Sessions.Sessions.Count == sessions.Length, "the sessions");
        Dispatcher.UIThread.RunJobs();
    }

    private async Task<ExplorerWindow> Open(Location? location = null)
    {
        var window = await _shell.Open(location);
        window.Activate();
        await WaitFor(() => Sessions.IsAvailable, "the sessions");
        window.UpdateLayout();
        return window;
    }

    private static SegmentButton Segment(ExplorerWindow window)
    {
        window.UpdateLayout();
        return window.StatusBar.Segments[SegmentKind.Sessions];
    }

    private static async Task<SessionList> ShowList(ExplorerWindow window)
    {
        window.UpdateLayout();
        window.Click(window.CenterOf(window.CommandBar.Sessions));
        await WaitFor(() => window.Claude.List?.IsEffectivelyVisible == true, "the list");
        Dispatcher.UIThread.RunJobs();
        return window.Claude.List!;
    }

    private static void Press(Button button)
    {
        Assert.True(button.IsEffectivelyVisible, $"{AutomationProperties.GetName(button)} is hidden");
        button.Focus();
        var top = TopLevel.GetTopLevel(button)!;
        top.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);

        // The list may have closed already.
        if (top.PlatformImpl is not null)
            top.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
    }

    // Starting

    [AvaloniaFact]
    public async Task Button_starts_a_background_session()
    {
        Has();
        var window = await Open();
        window.Click(window.CenterOf(window.CommandBar.ClaudeCode));
        await WaitFor(() => _shell.Started.Count == 1, "started");
        Assert.Equal(("Claude session", _shell.Temp.Path), _shell.Started[0]);
    }

    [AvaloniaFact]
    public async Task Without_background_sessions_everything_is_as_before()
    {
        var answer = new TaskCompletionSource();
        _shell.ClaudeDelay = answer.Task;
        var window = await _shell.Open();
        await WaitFor(() => window.CommandBar.ClaudeCode.IsVisible, "the button");
        window.UpdateLayout();

        // Pressed before Claude Code has answered.
        window.Click(window.CenterOf(window.CommandBar.ClaudeCode));
        Assert.Empty(_shell.Started);
        answer.SetResult();
        await WaitFor(() => _shell.Started.Count == 1, "started");
        Assert.Equal("Claude Code", _shell.Started[0].What);
        Assert.False(window.CommandBar.Sessions.IsVisible);
        Assert.Null(Segment(window).Segment);
        Assert.Null(window.ErrorText);
    }

    // The list

    [AvaloniaFact]
    public async Task List_shows_all_sessions_in_groups()
    {
        var here = _shell.Temp.Path;
        Has(new("Here", here, "busy"), new("Far", @"Q:\far", "idle", false), new("Ask", @"Q:\far", "waiting"), new("Old", here, "off"));
        var window = await Open();
        var list = await ShowList(window);
        Assert.Equal(["Needs you", "Ask", $"In {Path.GetFileName(here)}", "Here", "Elsewhere", "Far", "\u25B8  Not running (1)"], list.Texts);
        var rows = list.Rows.ToList();
        Assert.Equal(["Needs you, waiting for permission", "Working", "Ready for your next message"], rows.Select(r => r.StateText));

        Assert.Equal((false, true, true, false), (rows[0].Tag.IsVisible, rows[0].Open.IsVisible, rows[0].Stop.IsVisible, rows[0].GoTo.IsVisible));
        Assert.Equal((true, false, false, true), (rows[2].Tag.IsVisible, rows[2].Open.IsVisible, rows[2].Stop.IsVisible, rows[2].GoTo.IsVisible));
        Assert.Equal(("Open Ask", "Stop Ask"), (AutomationProperties.GetName(rows[0].Open), AutomationProperties.GetName(rows[0].Stop)));
        Assert.Contains("in a terminal", AutomationProperties.GetName(rows[2]), StringComparison.Ordinal);

        Press(list.NotRunning);
        var old = list.Rows.Last();
        Assert.Equal(("Old", true, false), (old.Session.Name, old.Open.IsVisible, old.Stop.IsVisible));
    }

    [AvaloniaFact]
    public async Task Empty_list_says_so_and_opens_with_powerline_off()
    {
        Has();
        _shell.Services.Settings.Update(s => s with { StatusBar = s.StatusBar with { IsPowerline = false } });
        var window = await Open(Location.ThisPc);
        Assert.Equal(["No session is running."], (await ShowList(window)).Texts);
    }

    [AvaloniaFact]
    public async Task Sessions_are_opened_again()
    {
        Has(new("Here", _shell.Temp.Path, "busy"), new("Old", _shell.Temp.Path, "off"));
        var window = await Open();
        Press((await ShowList(window)).Rows.First().Open);
        await WaitFor(() => _shell.Started.Count == 1 && window.Claude.List is null, "opened");
        var list = await ShowList(window);
        Press(list.NotRunning);
        _shell.TerminalError = "The folder no longer exists.";
        Press(list.Rows.Last().Open);
        await WaitFor(() => window.ErrorText is not null, "the error");
        Assert.Equal([("Claude session here", _shell.Temp.Path), ("Claude session old", _shell.Temp.Path)], _shell.Started);
        Assert.Contains("'Old' could not be opened. The folder", window.ErrorText, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task Only_working_sessions_are_asked_about_before_stopping()
    {
        var here = _shell.Temp.Path;
        Has(new("Busy", here, "busy"), new("Done", here, "done"));
        var window = await Open();
        var list = await ShowList(window);
        var (busy, done) = (list.Rows.First(), list.Rows.Last());
        Press(done.Stop);
        Assert.Equal(["done"], _shell.ClaudeStopped);

        Press(busy.Stop);
        Assert.Contains("conversation is kept", busy.StateText, StringComparison.Ordinal);
        Assert.True(busy.Keep.IsFocused);
        Press(busy.Keep);
        Assert.Equal(("Working", true), (busy.StateText, busy.Stop.IsFocused));
        Assert.Single(_shell.ClaudeStopped);

        _shell.ClaudeError = "No session matching";
        Press(busy.Stop);
        Press(busy.Confirm);
        await WaitFor(() => window.ErrorText is not null, "the error");
        Assert.Equal(["done", "busy"], _shell.ClaudeStopped);
        Assert.Contains("'Busy' could not be stopped. No session", window.ErrorText, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task Question_disappears_when_the_work_is_done()
    {
        Has(new Entry("Busy", _shell.Temp.Path, "busy"));
        var window = await Open();
        var row = (await ShowList(window)).Rows.Single();
        Press(row.Stop);
        await Changes(new Entry("Busy", _shell.Temp.Path, "done"));
        await WaitFor(() => row.StateText == "Finished", "the state");
        Assert.True(row.Stop.IsVisible && !row.Confirm.IsVisible && row.Stop.IsFocused);
    }

    [AvaloniaFact]
    public async Task Goes_to_the_folder_in_its_tab_or_a_new_one()
    {
        var sub = _shell.Temp.Folder("sub");
        Has(new("Sub", sub.Path, "idle", false), new("Gone", "no folder", "idle", false));
        var window = await Open();
        Press((await ShowList(window)).Rows.First().GoTo);
        await Loaded(window.Tabs.Active!, sub);
        Assert.Equal(2, window.Tabs.All.Count);

        window.Tabs.Activate(window.Tabs.All[0]);
        await WaitFor(() => window.Claude.List is null, "the list to close");
        Press((await ShowList(window)).Rows.First().GoTo);
        Assert.Equal((2, sub), (window.Tabs.All.Count, window.Tabs.Active!.Location));
        Press((await ShowList(window)).Rows.Last().GoTo);
        await WaitFor(() => window.ErrorText is not null, "the error");
    }

    [AvaloniaFact]
    public async Task Update_keeps_the_list_open_and_the_focus_in_place()
    {
        var here = _shell.Temp.Path;
        Has(new("A", here, "busy"), new("B", here, "busy"));
        var window = await Open();
        var list = await ShowList(window);
        Assert.True(list.Rows.First().Open.IsFocused, $"{AutomationProperties.GetName((Control)TopLevel.GetTopLevel(list)!.FocusManager!.GetFocusedElement()!)} has it");
        var row = list.Rows.Last();
        row.Stop.Focus();

        await Changes(new("A", here, "busy"), new("B", here, "waiting"), new("C", @"Q:\far", "busy"));
        Assert.Same(row, list.Rows.First());
        Assert.True(list.IsEffectivelyVisible);
        Assert.True(row.Stop.IsFocused, $"{TopLevel.GetTopLevel(list)!.FocusManager?.GetFocusedElement()}");

        await Changes(new Entry("A", here, "busy"));
        Assert.Equal("A", list.Rows.Single().Session.Name);
        Assert.True(list.Rows.Single().Open.IsFocused);

        TopLevel.GetTopLevel(list)!.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
        await WaitFor(() => window.Claude.List is null, "the list to close");
        Assert.True(window.CommandBar.Sessions.IsFocused);
    }

    [AvaloniaFact]
    public async Task List_fits_into_the_smallest_window()
    {
        Has([.. Enumerable.Range(0, 20).Select(i => new Entry($"A very long name of a session that does not fit {i}", $@"Q:\{new string('x', 90)}\{i}", "busy"))]);
        var window = await Open();
        (window.Width, window.Height) = (480, 320);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var list = await ShowList(window);
        Assert.True(list.Bounds.Height <= 200 && list.Extent.Height > list.Viewport.Height && list.Extent.Width <= list.Viewport.Width, $"{list.Bounds} {list.Extent}");
        Assert.All(list.Rows, r =>
        {
            var right = r.Stop.TranslatePoint(new Point(r.Stop.Bounds.Width, 0), list)!.Value.X;
            Assert.True(right <= list.Bounds.Width, $"{right}");
        });
    }

    [AvaloniaFact]
    public async Task List_scrolls_with_the_wheel_and_the_keyboard()
    {
        Has([.. Enumerable.Range(0, 30).Select(i => new Entry($"Session{i}", _shell.Temp.Path, "busy"))]);
        var window = await Open();
        var list = await ShowList(window);
        var top = TopLevel.GetTopLevel(list)!;
        Assert.True(list.Extent.Height > list.Viewport.Height, $"{list.Extent} {list.Viewport}");
        top.MouseWheel(list.TranslatePoint(new Point(60, 60), top)!.Value, new Vector(0, -2));
        Dispatcher.UIThread.RunJobs();
        Assert.True(list.Offset.Y > 0, "the wheel does nothing");

        list.Rows.Last().Open.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var bottom = list.Rows.Last().Open.TranslatePoint(new Point(0, list.Rows.Last().Open.Bounds.Height), list)!.Value.Y;
        Assert.True(bottom <= list.Bounds.Height + 0.5, $"{bottom}");
    }

    [AvaloniaFact]
    public async Task List_closes_when_sessions_are_no_longer_available()
    {
        Has();
        var window = await Open();
        await ShowList(window);
        _shell.ClaudeList = null;
        for (var i = 0; i < 3; i++)
        {
            var before = _shell.ClaudeRequests;
            Assert.NotNull(window.Claude.List);
            Sessions.Refresh();
            await WaitFor(() => _shell.ClaudeRequests > before, "a request");
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();
        }

        await WaitFor(() => window.Claude.List is null && !window.CommandBar.Sessions.IsVisible, "the list to close");
    }

    // Status bar and tabs

    [AvaloniaFact]
    public async Task Segment_counts_only_the_open_folder()
    {
        var here = _shell.Temp.Path;
        Has(new("A", here, "busy"), new("B", @"Q:\far", "waiting"));
        var window = await Open();
        await WaitFor(() => Segment(window).Segment?.Text == "1 working", "the segment");
        await Changes(new("A", here, "busy"), new("B", here, "waiting"), new("C", here, "off"));
        Assert.Equal(("1 needs you", "1 Claude session needs you"), (Segment(window).Segment!.Text, Segment(window).Segment!.Name));

        window.Click(window.CenterOf(Segment(window)));
        await WaitFor(() => window.Claude.List?.IsEffectivelyVisible == true, "the list");
        TopLevel.GetTopLevel(window.Claude.List!)!.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);

        _shell.Services.Settings.Update(s => s with { StatusBar = s.StatusBar with { ShowSessions = false } });
        Assert.Null(Segment(window).Segment);
        Assert.True(window.CommandBar.Sessions.IsVisible);
        _shell.Services.Settings.Update(s => s with { StatusBar = s.StatusBar with { ShowSessions = true } });

        window.Tabs.Add(_shell.Services.OpenTab(Location.ThisPc));
        await Loaded(window.Tabs.Active!, Location.ThisPc);
        Assert.Null(Segment(window).Segment);
    }

    [AvaloniaFact]
    public async Task Option_applies_at_once_in_every_window()
    {
        Has(new Entry("A", _shell.Temp.Path, "busy"));
        var window = await Open();
        var other = await _shell.Open();
        await WaitFor(() => Segment(window).Segment is not null && Segment(other).Segment is not null, "the segments");
        _shell.Services.Settings.Update(s => s with { StatusBar = s.StatusBar with { ShowSessions = false } });
        Dispatcher.UIThread.RunJobs();
        Assert.Null(Segment(window).Segment);
        Assert.Null(Segment(other).Segment);
    }

    [AvaloniaFact]
    public void Segment_is_the_last_one_to_be_left_out()
    {
        var repository = new RepositoryState(@"F:\webshop")
        {
            Head = new("feature/cart", "f9951e4aaaa", "refs/remotes/origin/feature/cart", Ahead: 2, Behind: 1), Remotes = ["origin"],
            Operation = GitOperation.Merge, Changes = [new("a", GitChangeKind.Conflict), new("b", GitChangeKind.Changed)],
        };
        var state = new StatusBarState(7, 1, "14 KB", null, repository, [], "412 GB", "1.81 TB", "F:", new(1, 0, 1));
        var panel = new SegmentPanel();
        foreach (var segment in Segments.Of(state, new()))
            panel[segment.Kind].Segment = segment;
        var window = new Window { Content = panel, Width = 1400 };
        window.Show();
        var gone = new List<SegmentKind>();
        for (var width = 1400; width >= 300; width -= 10)
        {
            window.Width = width;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            gone.AddRange(panel.Segments.Where(s => s.Segment is not null && !s.IsFitting).Select(s => s.Kind).Except(gone));
        }

        Assert.Equal([SegmentKind.FreeSpace, SegmentKind.Selection, SegmentKind.Operation, SegmentKind.Sync, SegmentKind.Sessions], gone);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Sessions_of_a_repository_belong_to_its_subfolders()
    {
        _shell.Git.Init().Commit("a");
        var sub = Directory.CreateDirectory(Path.Combine(_shell.Git.Repo, "sub")).FullName;
        Has(new Entry("A", _shell.Git.Repo, "busy"));
        var window = await Open(LocationParser.FromPath(sub));
        await WaitFor(() => Segment(window).Segment?.Text == "1 working", "the segment");
        Assert.Equal(ClaudeState.Working, window.Strip.Items.Single().Mark);
    }

    [AvaloniaFact]
    public async Task Marks_of_working_sessions_turn_in_the_accent_color()
    {
        Assert.SkipUnless(Motion.IsWanted, "Animations are turned off in Windows.");
        var accent = Color.FromRgb(0xA0, 0x10, 0x40);
        Palette.Current.Apply(new PlatformColorValues { AccentColor1 = accent });
        try
        {
            Assert.Equal(accent, ((ISolidColorBrush)Palette.Current.Claude).Color);
            Has(new Entry("A", _shell.Temp.Path, "busy"));
            var window = await Open();
            await WaitFor(() => window.Strip.Items.Single().Mark == ClaudeState.Working && Segment(window).Segment is not null, "the marks");

            async Task<bool> IsTurning()
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                await Task.Delay(100);
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                return Turning.IsRunning;
            }

            Assert.True(await IsTurning());
            window.PlatformImpl!.Deactivated!();
            Dispatcher.UIThread.RunJobs();
            Assert.False(await IsTurning());
            window.PlatformImpl!.Activated!();
            Dispatcher.UIThread.RunJobs();
            Assert.True(await IsTurning());

            await Changes(new Entry("A", _shell.Temp.Path, "done"));
            await WaitFor(() => window.Strip.Items.Single().Mark == ClaudeState.Finished, "the end");
            await IsTurning();
            Assert.False(await IsTurning());
        }
        finally
        {
            Palette.Current.Apply(new PlatformColorValues());
        }
    }

    [AvaloniaFact]
    public async Task Tabs_show_the_most_urgent_state()
    {
        var sub = _shell.Temp.Folder("sub");
        Has(new("A", _shell.Temp.Path, "busy"), new("B", _shell.Temp.Path, "waiting"), new("C", sub.Path, "done"));
        var window = await Open();
        window.Tabs.Add(_shell.Services.OpenTab(sub), activate: false);
        await WaitFor(() => window.Strip.Items.Select(t => t.Mark).SequenceEqual([ClaudeState.NeedsUser, ClaudeState.Finished]), "the marks");
        var peer = ControlAutomationPeer.CreatePeerForElement(window.Strip.Items.Last());
        Assert.Equal(("sub, Claude: Finished", AutomationControlType.TabItem, true), (peer.GetName(), peer.GetAutomationControlType(), peer.IsControlElement()));

        window.Tabs.All[1].Navigate(Location.ThisPc);
        await WaitFor(() => window.Strip.Items.Last().Mark is null, "no mark");
        Assert.DoesNotContain("Claude", AutomationProperties.GetName(window.Strip.Items.Last()), StringComparison.Ordinal);

        // A tab keeps its mark in another window.
        var other = await _shell.Open(Location.ThisPc);
        var tab = window.Tabs.All[0];
        window.Tabs.Remove(tab);
        other.Tabs.Add(tab);
        await WaitFor(() => other.Strip.Items.Last().Mark == ClaudeState.NeedsUser, "the mark");
    }

    [AvaloniaFact]
    public async Task Restored_tab_is_not_touched_for_its_mark()
    {
        _shell.Git.Init().Commit("a");
        var sub = LocationParser.FromPath(Directory.CreateDirectory(Path.Combine(_shell.Git.Repo, "sub")).FullName);
        Has(new Entry("A", _shell.Git.Repo, "busy"));
        var window = await _shell.Open(sub);
        window.Tabs.Add(_shell.Services.OpenTab(_shell.Folder));
        await Loaded(window.Tabs.Active!, _shell.Folder);
        window.Close();
        _shell.Restart();
        window = _shell.Services.Windows.Launch([]);
        window.Activate();
        await WaitFor(() => Sessions.IsAvailable, "the sessions");
        var tab = window.Strip.Items.First();
        Assert.Equal((false, null), (tab.Tab.HasOpened, tab.Mark));
        window.Tabs.Activate(tab.Tab);
        await WaitFor(() => tab.Mark == ClaudeState.Working, "the mark");
    }

    // When it looks

    [AvaloniaFact]
    public async Task Looks_only_while_a_window_is_active()
    {
        Has();
        var window = await Open();

        // Windows without a screen do not notice each other.
        window.PlatformImpl!.Deactivated!();
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.IsActive);
        var count = _shell.ClaudeRequests;
        _shell.Clock.Advance(TimeSpan.FromMinutes(10));
        await Task.Delay(100);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(count, _shell.ClaudeRequests);

        window.Activate();
        await WaitFor(() => _shell.ClaudeRequests == count + 1, "a request");
    }

    [AvaloniaFact]
    public async Task Signal_of_a_session_is_noticed()
    {
        Has();
        var window = await Open();
        var count = _shell.ClaudeRequests;
        var settings = (Fex.Windows.Claude.SessionSettings)_shell.Services.Provider.GetService(typeof(Fex.Windows.Claude.SessionSettings))!;
        await File.WriteAllTextAsync(settings.SignalPath, "\r\n");
        await WaitFor(() =>
        {
            _shell.Clock.Advance(TimeSpan.FromMilliseconds(100));
            return _shell.ClaudeRequests > count;
        }, "a request");
        Assert.NotNull(window);
    }
}
