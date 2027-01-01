using System.Net;
using System.Net.Sockets;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fex.App.Appearance;
using Fex.App.Files;
using Fex.App.StatusBar;
using Fex.App.Tests.Git;
using Fex.App.Windows;
using Fex.Core.Git;
using Fex.Core.Navigation;
using Fex.Core.Settings;
using Fex.Core.StatusBar;
using Location = Fex.Core.Navigation.Location;
using static Fex.App.Tests.TestShell;

namespace Fex.App.Tests.StatusBar;

public sealed class StatusBarTests : RepositoryTestBase
{
    private void Change(Func<StatusBarOptions, StatusBarOptions> change)
    {
        Settings.Update(s => s with { StatusBar = change(s.StatusBar) });
        Dispatcher.UIThread.RunJobs();
    }

    private static IEnumerable<SegmentButton> Shown(ExplorerWindow window)
    {
        window.UpdateLayout();
        return window.StatusBar.Segments.Segments.Where(s => s.IsEffectivelyVisible && s.IsFitting);
    }

    private static string Texts(ExplorerWindow window) => string.Join(" | ", Shown(window).Select(s => s.Segment!.Text));

    private static void ClickOn(ExplorerWindow window, SegmentKind kind)
    {
        window.UpdateLayout();
        window.Click(window.CenterOf(window.StatusBar.Segments[kind]));
    }

    private static Task Shows(ExplorerWindow window, string texts) => WaitFor(() => Texts(window) == texts, texts);

    /// <summary>A branch with a server that has one commit more, and the repository two.</summary>
    private void AheadAndBehind()
    {
        var server = Git.Folder("server");
        Git.Init(server).Commit("a", repo: server);
        Git.Git(Git.Path, "clone", "-q", "server", "repo");
        Git.Commit("b", repo: server);
        Git.Git(Git.Repo, "fetch", "-q");
        Git.Commit("c");
        Git.Commit("d");
    }

    private void MergeConflict()
    {
        Git.Init().Commit("a");
        Git.Git(Git.Repo, "switch", "-q", "-c", "other");
        Git.Commit("a");
        Git.Git(Git.Repo, "switch", "-q", "main");
        Git.Commit("a");
        Git.TryGit(Git.Repo, "merge", "other");
    }

    /// <summary>A server that never answers, so that commands run until they are canceled.</summary>
    private static (TcpListener Server, string Address) SilentServer()
    {
        var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        return (server, $"http://localhost:{((IPEndPoint)server.LocalEndpoint).Port}/x");
    }

    [AvaloniaFact]
    public async Task Repository_at_a_glance()
    {
        AheadAndBehind();
        Git.Write("e", "x");
        var window = await OpenRepo();
        await Shows(window, "4 items | 1 | \u21912 \u21931 | main | 442 GB free");
        Assert.False(window.CommandBar.Branch.IsEffectivelyVisible);
        Assert.True(window.CommandBar.Push.IsEffectivelyVisible);

        window.Tabs.Active!.Navigate(Shell.Folder);
        await Loaded(window.Tabs.Active, Shell.Folder);
        await Shows(window, "0 items | 442 GB free");
        window.Tabs.Active.Navigate(Location.ThisPc);
        await Loaded(window.Tabs.Active, Location.ThisPc);
        await WaitFor(() => Shown(window).Count() == 1, "only the items");
    }

    [AvaloniaFact]
    public async Task Powerline_off_changes_every_window()
    {
        Settings.Update(s => s with { ShowPreviewPane = false });
        Git.Init().Commit("a");
        Git.Write("b", "x");
        var window = await OpenRepo();
        var other = await OpenRepo();
        await Shows(other, "2 items | 1 | main | 442 GB free");

        Change(o => o with { IsPowerline = false });
        foreach (var each in new[] { window, other })
        {
            Assert.Empty(Shown(each));
            Assert.Equal("2 items", each.Status);
            Assert.True(each.StatusBar.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "2 items" && t.IsVisible).IsEffectivelyVisible);
            Assert.True(each.CommandBar.Branch.IsEffectivelyVisible && each.CommandBar.Fetch.IsEffectivelyVisible);
        }

        Change(o => o with { IsPowerline = true });
        await Shows(window, "2 items | 1 | main | 442 GB free");
        await Shows(other, "2 items | 1 | main | 442 GB free");
    }

    [AvaloniaFact]
    public async Task Branch_and_remote_buttons_appear_where_the_user_wants()
    {
        Git.Init().Commit("a");
        var window = await OpenRepo();
        var bar = window.CommandBar;
        void Check(BranchPlace place, bool hasRemotes, bool isPowerline, (bool Segment, bool Branch, bool Remotes) expected)
        {
            Change(o => o with { IsPowerline = isPowerline, BranchPlace = place, HasRemoteButtons = hasRemotes });
            window.UpdateLayout();
            Assert.Equal(expected, (Shown(window).Any(s => s.Kind == SegmentKind.Branch), bar.Branch.IsEffectivelyVisible, bar.Push.IsEffectivelyVisible));
        }

        Check(BranchPlace.StatusBar, true, true, (true, false, true));
        Check(BranchPlace.StatusBar, false, true, (true, false, false));
        Assert.False(bar.HasGit);
        Check(BranchPlace.CommandBar, true, true, (false, true, true));
        Check(BranchPlace.CommandBar, false, true, (false, true, false));
        Check(BranchPlace.Both, true, true, (true, true, true));
        Check(BranchPlace.StatusBar, false, false, (false, true, true));
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Command_bar_without_the_branch_fits_at_every_width(bool hasRemotes)
    {
        Git.Init().Commit("a");
        Shell.Programs = new("powershell.exe", "claude.exe");
        Change(o => o with { HasRemoteButtons = hasRemotes });
        var window = await OpenRepo();
        var bar = window.CommandBar;
        await WaitFor(() => bar.ClaudeCode.IsVisible, "the buttons");
        for (var width = 480; width <= 1400; width += 20)
        {
            window.Width = width;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var used = bar.Commands.Children.Where(c => c.IsVisible).Max(c => c.Bounds.Right);
            Assert.True(used <= bar.Commands.Bounds.Width + 0.5, $"{used} of {bar.Commands.Bounds.Width} at {width}");
        }
    }

    [AvaloniaFact]
    public async Task Branch_segment_opens_the_menu_and_follows_the_branch()
    {
        Git.Init().Commit("a");
        var window = await OpenRepo();
        await Shows(window, "1 item | main | 442 GB free");
        ClickOn(window, SegmentKind.Branch);
        Assert.NotNull(window.CommandBar.OpenMenu);
        Git.Git(Git.Repo, "switch", "-q", "-c", "feature/x");
        await Shows(window, "1 item | feature/x | 442 GB free");
        Git.Git(Git.Repo, "switch", "-q", "--detach");
        var id = Git.Git(Git.Repo, "rev-parse", "HEAD")[..7];
        await Shows(window, $"1 item | {id} | 442 GB free");
    }

    [AvaloniaFact]
    public async Task Refused_repository_shows_the_message_on_a_click()
    {
        Git.Init().Commit("a");
        Git.Write(@".git\config", "[broken");
        var window = await OpenRepo();
        await Shows(window, "1 item | Git refused | 442 GB free");
        ClickOn(window, SegmentKind.Branch);
        Assert.Contains("config", window.ErrorText);
    }

    [AvaloniaFact]
    public async Task Ahead_and_behind_offers_the_remote_commands()
    {
        AheadAndBehind();
        var window = await OpenRepo();
        await WaitFor(() => window.Git.CanPull, "ready");
        ClickOn(window, SegmentKind.Sync);
        await Task.Delay(100);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(window.Repository.State!.Running);
        var items = window.StatusBar.RemoteMenu!.Items.Cast<MenuItem>().ToList();
        Assert.Equal(["Fetch", "Pull", "Push"], items.Select(i => i.Header));
        Assert.All(items, i => Assert.True(i.IsEnabled));

        // The server got another commit meanwhile.
        Git.Commit("f", repo: Git.Folder("server"));
        items[0].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        await Shows(window, "3 items | \u21912 \u21932 | main | 442 GB free");
    }

    [AvaloniaFact]
    public async Task Unfinished_merge_disables_pull_in_the_menu()
    {
        AheadAndBehind();
        Git.Commit("b");
        Git.TryGit(Git.Repo, "merge", "origin/main");
        var window = await OpenRepo();
        await WaitFor(() => Texts(window).StartsWith("4 items | 1 conflict | Merging | 1 |", StringComparison.Ordinal), "the conflict");
        ClickOn(window, SegmentKind.Sync);
        var pull = window.StatusBar.RemoteMenu!.Items.Cast<MenuItem>().Single(i => (string)i.Header! == "Pull");
        Assert.False(pull.IsEnabled);
    }

    [AvaloniaFact]
    public async Task Changes_are_only_read_while_someone_sees_them()
    {
        Settings.Update(s => s with { ShowPreviewPane = false });
        Git.Init().Commit("a");
        Git.Write("b", "x");
        var window = await OpenRepo();
        await Until(window, s => s is { Changes.Count: 1, History: null }, "changes with a closed pane");

        // Git keeps what it has read, but does not look again.
        window.WindowState = WindowState.Minimized;
        await ReadsNothing("c");
        window.WindowState = WindowState.Normal;
        await Until(window, s => s.Changes is { Count: 2 }, "changes again");
        Change(o => o with { ShowChanges = false });
        await ReadsNothing("d");
        Change(o => o with { ShowChanges = true });
        await Until(window, s => s.Changes is { Count: 3 }, "changes with the option");
        Change(o => o with { IsPowerline = false });
        await ReadsNothing("e");

        async Task ReadsNothing(string file)
        {
            // A read that has already begun may end.
            await Task.Delay(300);
            Dispatcher.UIThread.RunJobs();
            var before = window.Repository.State!.Changes;
            Git.Write(file, "x");
            await Task.Delay(1500);
            Dispatcher.UIThread.RunJobs();
            Assert.Same(before, window.Repository.State!.Changes);
        }
    }

    [AvaloniaTheory]
    [InlineData("", "")]
    [InlineData("a", "")]
    [InlineData("a b", "a b")]
    public async Task Changes_are_shown_on_a_click(string selected, string after)
    {
        Git.Init().Commit("a");
        Git.Write("b", "x");
        Settings.Update(s => s with { ShowPreviewPane = selected.Length > 0, RepositoryView = RepositoryView.History });
        var window = await OpenRepo();
        await WaitFor(() => Shown(window).Any(s => s.Kind == SegmentKind.Changes), "the segment");
        foreach (var name in selected.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            window.Click(name, RawInputModifiers.Control);
        Assert.Equal(selected, window.Selected());

        ClickOn(window, SegmentKind.Changes);
        window.UpdateLayout();
        Assert.Equal(after, window.Selected());
        Assert.True(window.RepositoryPane.IsEffectivelyVisible && window.RepositoryPane.Changes.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task Left_segments_select()
    {
        foreach (var name in new[] { "a1", "a2", "b1" })
            Shell.Temp.File(name, "123");
        var window = await Shell.Open();
        window.Tabs.Active!.SetFilter("a");
        await ShowsItems(window, "a1", "a2");
        ClickOn(window, SegmentKind.Items);
        Assert.Equal("a1 a2", window.Selected());
        Assert.True(window.List.IsFocused);
        Assert.StartsWith("2 items | 2 selected, 6 bytes |", Texts(window));

        ClickOn(window, SegmentKind.Selection);
        Assert.Equal("", window.Selected());

        Change(o => o with { ShowSelection = false });
        ClickOn(window, SegmentKind.Items);
        Assert.Equal("a1 a2", window.Selected());
        Assert.StartsWith("2 items | 442", Texts(window));
    }

    // Running commands

    [AvaloniaFact]
    public async Task Running_command_replaces_ahead_and_behind_and_can_be_canceled()
    {
        var (server, address) = SilentServer();
        using var listener = server;
        Git.Init().Commit("a");
        Git.Git(Git.Repo, "remote", "add", "origin", address);
        var window = await OpenRepo();
        var other = await OpenRepo();
        await Shows(window, "1 item | No upstream | main | 442 GB free");
        var top = window.List.TranslatePoint(default, window);

        Click(window.CommandBar.Fetch);
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(Shown(window), s => s.Kind == SegmentKind.Progress);
        await Shows(window, "1 item | Fetching... | main | 442 GB free");
        await Shows(other, "1 item | Fetching... | main | 442 GB free");
        Assert.False(window.Activity.IsVisible);
        Assert.Equal(top, window.List.TranslatePoint(default, window));

        // A click only opens the list.
        ClickOn(other, SegmentKind.Progress);
        Assert.NotNull(other.Repository.State!.Running);
        Assert.Equal(["Fetching..."], other.StatusBar.List!.Texts);
        Click(other.StatusBar.List.CancelButtons.Single());
        await Shows(window, "1 item | No upstream | main | 442 GB free");
        await WaitFor(() => other.StatusBar.List is null, "the list has closed");
    }

    [AvaloniaFact]
    public async Task Clone_outside_of_a_repository_and_a_fetch()
    {
        var (server, address) = SilentServer();
        using var listener = server;
        Git.Init().Commit("a");
        Git.Git(Git.Repo, "remote", "add", "origin", address);
        var outside = await Shell.Open();
        Assert.True(GitAddress.TryParse(address + ".git", out var source));
        _ = Shell.Services.Clones.Run(source, (FolderLocation)At(Git.Folder("projects")));
        await Shows(outside, "0 items | Cloning x... | 442 GB free");

        var window = await OpenRepo();
        await WaitFor(() => window.CommandBar.Fetch.IsEnabled, "ready");
        Click(window.CommandBar.Fetch);
        await Shows(window, "1 item | 2 running | main | 442 GB free");
        Change(o => o with { ShowProgress = false });
        Assert.Equal(["Fetching...", "Cloning x..."], window.Activity.Texts);
        await Shows(window, "1 item | No upstream | main | 442 GB free");
        Change(o => o with { ShowProgress = true });
        Assert.Empty(window.Activity.Texts);

        ClickOn(window, SegmentKind.Progress);
        Assert.Equal(["Fetching...", "Cloning x..."], window.StatusBar.List!.Texts);
        Click(window.StatusBar.List.CancelButtons.First());
        await Shows(window, "1 item | Cloning x... | main | 442 GB free");
        Click(window.StatusBar.List!.CancelButtons.Single());
        await Shows(window, "1 item | No upstream | main | 442 GB free");
        await Shows(outside, "0 items | 442 GB free");
    }

    // Free space

    [AvaloniaFact]
    public async Task Free_space_follows_changed_files()
    {
        var window = await Shell.Open();
        await Shows(window, "0 items | 442 GB free");
        Assert.Equal(
            $"442 GB of {ItemText.Size(1863L << 30)} free on {Path.GetPathRoot(Shell.Temp.Path)!.TrimEnd('\\')}",
            AutomationProperties.GetName(window.StatusBar.Segments[SegmentKind.FreeSpace]));
        Shell.Space = new(5L << 30, 1863L << 30);
        Shell.Temp.File("large", "x");
        await ShowsItems(window, "large");
        await WaitFor(() =>
        {
            Shell.Clock.Advance(FreeSpace.Interval);
            return Texts(window) == $"1 item | {ItemText.Size(5L << 30)} free";
        }, "the new space");

        Shell.Space = null;
        Change(o => o with { ShowFreeSpace = false });
        await Shows(window, "1 item");
    }

    // Space, shapes and colors

    [AvaloniaTheory]
    [InlineData(StatusBarStyle.Colorful)]
    [InlineData(StatusBarStyle.Subtle)]
    public async Task What_matters_stays_in_the_smallest_window(StatusBarStyle style)
    {
        MergeConflict();
        Git.Git(Git.Repo, "branch", "-m", "feature/a-name-that-is-really-much-too-long-for-a-small-window");
        Change(o => o with { Style = style });
        var window = await OpenRepo();
        window.Click("a");
        window.Width = 1400;
        await WaitFor(() => Shown(window).Count() == 7, "everything");
        var previous = 7;
        var gone = new List<SegmentKind>();
        for (var width = 1400; width >= 480; width -= 10)
        {
            var before = Shown(window).Select(s => s.Kind).ToList();
            window.Width = width;
            Dispatcher.UIThread.RunJobs();
            var shown = Shown(window).ToList();
            gone.AddRange(before.Except(shown.Select(s => s.Kind)));
            Assert.True(shown.Count <= previous);
            previous = shown.Count;

            // Only the tips may lie in the next one, and nothing leaves the window.
            var overlap = SegmentButton.OverlapOf(shown[0].Look);
            for (var i = 1; i < shown.Count; i++)
                Assert.True(shown[i].Bounds.X >= shown[i - 1].Bounds.Right - overlap - 0.1, $"{shown[i].Kind} at {width}");
            Assert.True(shown[0].Bounds.X >= 0 && shown[^1].Bounds.Right <= window.ClientSize.Width + 0.1, $"{width}");
        }

        Assert.Equal([SegmentKind.FreeSpace, SegmentKind.Selection, SegmentKind.Operation], gone);
        Assert.Equal([SegmentKind.Items, SegmentKind.Conflicts, SegmentKind.Changes, SegmentKind.Branch], Shown(window).Select(s => s.Kind));
        var branch = window.StatusBar.Segments[SegmentKind.Branch];
        Assert.True(branch.Bounds.Width >= 90);
        Assert.Contains("feature/a-name-that-is-really-much-too-long-for-a-small-window", (string)ToolTip.GetTip(branch)!);
    }

    [AvaloniaFact]
    public async Task Tip_of_an_arrow_belongs_to_the_visible_segment()
    {
        Shell.Temp.File("a", "x");
        var window = await Shell.Open();
        window.Click("a");
        window.UpdateLayout();
        var segments = window.StatusBar.Segments;
        var (items, selection) = (segments[SegmentKind.Items], segments[SegmentKind.Selection]);
        Assert.True(items.Bounds.Right > selection.Bounds.X);
        Point In(double x, double y) => segments.TranslatePoint(new Point(x, y), window)!.Value;
        Assert.Same(items, window.InputHitTest(In(items.Bounds.Right - 2, 13)));
        Assert.Same(selection, window.InputHitTest(In(items.Bounds.Right - 2, 2)));
    }

    [AvaloniaTheory]
    [InlineData(PlatformThemeVariant.Light)]
    [InlineData(PlatformThemeVariant.Dark)]
    public void Text_of_every_segment_can_be_read(PlatformThemeVariant theme)
    {
        var palette = Palette.Current;
        palette.Apply(new PlatformColorValues { ThemeVariant = theme });
        foreach (var kind in Enum.GetValues<SegmentKind>())
        {
            var brushes = palette.Segment(kind);
            Check(brushes.Text, brushes.Background, $"{kind}");
            Check(brushes.Subtle, palette.Bar, $"{kind} subtle");
        }

        Check(palette.Segment(SegmentKind.Progress).Text, palette.SegmentProgress, "the filled part");
        var urgent = palette.Segment(SegmentKind.Sessions, isUrgent: true);
        Check(urgent.Text, urgent.Background, "a session that needs the user");
        foreach (var background in new[] { palette.Window, palette.Bar, palette.Content })
        {
            Check(palette.Finished, background, "the mark of a finished session");
        }

        // The user can choose any accent color.
        foreach (var accent in new[] { Colors.Black, Colors.White, Colors.Yellow, Colors.Navy, Color.FromRgb(0, 120, 212), Color.FromRgb(128, 128, 128) })
        {
            palette.Apply(new PlatformColorValues { ThemeVariant = theme, AccentColor1 = accent });
            foreach (var background in new[] { palette.Window, palette.Bar, palette.Content })
                Check(palette.Claude, background, $"the mark of Claude in {accent}");
        }

        palette.Apply(new PlatformColorValues());

        static void Check(IBrush text, IBrush background, string what)
        {
            var (a, b) = (Luminance(text), Luminance(background));
            var contrast = (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
            Assert.True(contrast >= 4.5, $"{what}: {contrast:0.00}");
        }

        static double Luminance(IBrush brush)
        {
            var color = ((ISolidColorBrush)brush).Color;
            Assert.Equal(255, color.A);
            return 0.2126 * Part(color.R) + 0.7152 * Part(color.G) + 0.0722 * Part(color.B);
        }

        static double Part(byte value) => value / 255.0 is var part && part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
    }

    [AvaloniaFact]
    public async Task Contrast_theme_uses_boxes_in_both_styles()
    {
        var window = await Shell.Open();
        try
        {
            foreach (var style in Enum.GetValues<StatusBarStyle>())
            {
                Change(o => o with { Style = style });
                Palette.Current.Apply(new PlatformColorValues { ContrastPreference = ColorContrastPreference.High });
                Dispatcher.UIThread.RunJobs();
                Assert.All(Shown(window), s => Assert.Equal(SegmentLook.Boxes, s.Look));
                Palette.Current.Apply(new PlatformColorValues());
                Dispatcher.UIThread.RunJobs();
                Assert.All(Shown(window), s => Assert.Equal(style == StatusBarStyle.Subtle ? SegmentLook.Plain : SegmentLook.Arrows, s.Look));
            }
        }
        finally
        {
            Palette.Current.Apply(new PlatformColorValues());
        }
    }

    // Keyboard and screen readers

    [AvaloniaFact]
    public async Task One_tab_stop_with_arrow_keys()
    {
        Git.Init().Commit("a");
        Git.Write("b", "x");
        var window = await OpenRepo();
        await Shows(window, "2 items | 1 | main | 442 GB free");
        var segments = window.StatusBar.Segments;
        SegmentButton? Focused() => window.FocusManager!.GetFocusedElement() as SegmentButton;

        window.List.Focus();
        var stops = 0;
        for (var i = 0; i < 60 && Focused() is null; i++)
            window.Press(Key.Tab);
        Assert.Same(segments[SegmentKind.Items], Focused());
        for (; Focused() is not null; stops++)
            window.Press(Key.Tab);
        Assert.Equal(1, stops);

        window.Press(Key.Tab, RawInputModifiers.Shift);
        Assert.NotNull(Focused());
        window.Press(Key.Home);
        Assert.Same(segments[SegmentKind.Items], Focused());
        window.Press(Key.Left);
        Assert.Same(segments[SegmentKind.Items], Focused());
        window.Press(Key.Right);
        Assert.Same(segments[SegmentKind.Changes], Focused());

        // Keys for files do not reach them from here.
        window.Tabs.Active!.Selection.SelectOnly(0);
        segments[SegmentKind.Changes].Focus();
        window.Press(Key.Delete);
        Assert.Empty(Shell.Requests);

        // The free space cannot be clicked.
        window.Press(Key.End);
        Assert.Same(segments[SegmentKind.Branch], Focused());
        window.Press(Key.Enter);
        Assert.NotNull(window.CommandBar.OpenMenu);
    }

    [AvaloniaFact]
    public async Task Names_are_words_and_only_the_selection_is_announced()
    {
        AheadAndBehind();
        var window = await OpenRepo();
        await Shows(window, "3 items | \u21912 \u21931 | main | 442 GB free");
        var segments = window.StatusBar.Segments;
        Assert.Equal("2 commits ahead, 1 commit behind", ControlAutomationPeer.CreatePeerForElement(segments[SegmentKind.Sync]).GetName());
        Assert.All(segments.Segments, s => Assert.Equal(AutomationLiveSetting.Off, AutomationProperties.GetLiveSetting(s)));

        var announced = ControlAutomationPeer.CreatePeerForElement(window.StatusBar.Announced);
        Assert.Equal(AutomationLiveSetting.Polite, announced.GetLiveSetting());
        Assert.Equal("3 items", announced.GetName());
        var changes = 0;
        announced.PropertyChanged += (_, e) => changes += e.Property == AutomationElementIdentifiers.NameProperty ? 1 : 0;
        window.Click("a");
        window.Click("c", RawInputModifiers.Control);
        Assert.StartsWith("3 items, 2 items selected", announced.GetName());
        Assert.Equal(2, changes);
    }

    // Settings page

    [AvaloniaFact]
    public async Task Bar_stays_below_the_settings_page_without_clicks()
    {
        Git.Init().Commit("a");
        Git.Write("b", "x");
        var window = await OpenRepo();
        await Shows(window, "2 items | 1 | main | 442 GB free");
        var place = window.StatusBar.TranslatePoint(default, window);
        window.Press(Key.F12);
        window.UpdateLayout();
        var page = window.SettingsPage!;
        Assert.Equal(place, window.StatusBar.TranslatePoint(default, window));
        Assert.True(page.TranslatePoint(new Point(0, page.Bounds.Height), window)!.Value.Y <= place!.Value.Y + 0.1);

        ClickOn(window, SegmentKind.Items);
        ClickOn(window, SegmentKind.Branch);
        Assert.Equal("", window.Selected());
        Assert.Null(window.CommandBar.OpenMenu);
        for (var i = 0; i < 40; i++)
        {
            window.Press(Key.Tab);
            Assert.IsNotType<SegmentButton>(window.FocusManager!.GetFocusedElement());
        }

        // Options are visible at once.
        page.BranchPlaces.SelectedIndex = (int)BranchPlace.CommandBar;
        page.BarStyle.SelectedIndex = (int)StatusBarStyle.Subtle;
        page.ShowFreeSpace.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("2 items | 1", Texts(window));
        Assert.Equal(SegmentLook.Plain, window.StatusBar.Segments[SegmentKind.Items].Look);
        window.Press(Key.F12);
        ClickOn(window, SegmentKind.Items);
        Assert.Equal("a b", window.Selected());
    }

    [AvaloniaFact]
    public async Task Every_option_of_the_page_works_and_keeps_its_value()
    {
        var window = await Shell.Open();
        window.Press(Key.F12);
        var page = window.SettingsPage!;
        var switches = page.PowerlineOptions.OfType<ToggleSwitch>().ToList();
        Assert.All(switches.Append(page.Powerline), s => Assert.True(s.IsChecked));
        foreach (var each in switches)
        {
            var before = Settings.Current.StatusBar;
            each.IsChecked = false;
            Assert.NotEqual(before, Settings.Current.StatusBar);
        }

        page.BarStyle.SelectedIndex = 1;
        page.BranchPlaces.SelectedIndex = 2;
        var changed = new StatusBarOptions
        {
            Style = StatusBarStyle.Subtle, BranchPlace = BranchPlace.Both, HasRemoteButtons = false, ShowSelection = false, ShowSync = false,
            ShowChanges = false, ShowOperation = false, ShowProgress = false, ShowFreeSpace = false, ShowSessions = false,
        };
        Assert.Equal(changed, Settings.Current.StatusBar);

        page.Powerline.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Assert.All(page.PowerlineOptions, o => Assert.False(o.IsEffectivelyEnabled));
        Assert.Equal(changed with { IsPowerline = false }, Settings.Current.StatusBar);
        page.Powerline.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.All(page.PowerlineOptions, o => Assert.True(o.IsEffectivelyEnabled));
        Assert.Equal(changed, Settings.Current.StatusBar);
        Assert.Contains("very large repositories", AutomationProperties.GetHelpText(page.ShowChanges));
    }
}
