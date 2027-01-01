using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Fex.App.Git;
using Fex.App.Windows;
using Fex.Core.Git;
using Fex.Core.Navigation;
using Fex.Core.Settings;
using Fex.Core.StatusBar;
using Fex.Core.Tests.Git;
using Location = Fex.Core.Navigation.Location;
using static Fex.App.Tests.TestShell;

namespace Fex.App.Tests.Git;

/// <summary>A window with real repositories in a temporary folder.</summary>
public abstract class RepositoryTestBase : IDisposable
{
    protected RepositoryTestBase() => Shell.Services.Settings.Update(s => s with { ShowPreviewPane = true, PreviewPaneWidth = 430 });

    protected TestShell Shell { get; } = new();

    protected GitSandbox Git => Shell.Git;

    protected SettingsStore Settings => Shell.Services.Settings;

    public void Dispose() => Shell.Dispose();

    protected static Location At(string path) => LocationParser.FromPath(path);

    protected async Task<ExplorerWindow> OpenRepo(string? folder = null)
    {
        var window = await Shell.Open(At(folder ?? Git.Repo));
        await WaitFor(() => window.Repository.State is not null, "a repository");
        return window;
    }

    protected static Task Until(ExplorerWindow window, Func<RepositoryState, bool> condition, string what) =>
        WaitFor(() => window.Repository.State is { } s && condition(s), what);

    protected static void Click(Button button)
    {
        Assert.True(button.IsEffectivelyEnabled, "The button is disabled");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    protected static async Task<T> Dialog<T>(ExplorerWindow window)
        where T : Window
    {
        await WaitFor(() => window.OwnedWindows.Count == 1, "a question");
        return Assert.IsType<T>(window.OwnedWindows[0]);
    }

    protected static string BranchText(ExplorerWindow window) => Avalonia.Automation.AutomationProperties.GetName(window.CommandBar.Branch)!;
}

public sealed class RepositoryPaneTests : RepositoryTestBase
{
    // Branch button

    [AvaloniaFact]
    public async Task Branch_button_shows_the_branch_and_its_counts()
    {
        var server = Git.Folder("server");
        Git.Init(server).Commit("a", repo: server);
        Git.Git(Git.Path, "clone", "-q", "server", "repo");
        Git.Commit("b", repo: server);
        Git.Git(Git.Repo, "fetch", "-q");
        Git.Commit("c");
        Git.Commit("d");
        var window = await OpenRepo();
        Assert.Equal("Branch main, 2 ahead, 1 behind", BranchText(window));

        Git.Git(Git.Repo, "switch", "-q", "--detach");
        await WaitFor(() => BranchText(window) == $"Commit {Git.Git(Git.Repo, "rev-parse", "HEAD")[..7]}, no branch", "no branch");
        Assert.False(window.CommandBar.Push.IsEnabled);
    }

    [AvaloniaFact]
    public async Task Outside_of_repositories_nothing_is_shown()
    {
        Git.Init();
        var window = await OpenRepo();
        Assert.Equal("Branch main", BranchText(window));
        Assert.True(window.CommandBar.HasGit);
        Assert.False(window.CommandBar.Push.IsEnabled);
        await WaitFor(() => window.RepositoryPane.Message == "There are no commits yet.", "empty history");

        window.Tabs.Active!.Navigate(Shell.Folder);
        await Loaded(window.Tabs.Active, Shell.Folder);
        await WaitFor(() => !window.CommandBar.HasGit, "no git");
        Assert.False(window.RepositoryPane.IsVisible);
        Assert.True(window.Preview.IsVisible);
    }

    // Pane

    [AvaloniaFact]
    public async Task Selection_decides_between_file_and_repository()
    {
        Git.Init();
        Git.Write("a.txt", "text");
        Git.Write("b.txt", "text");
        Git.Write(@"folder\c.txt", "text");
        for (var i = 0; i < 60; i++)
            Git.Git(Git.Repo, "commit", "-q", "--allow-empty", "-m", $"c{i}");
        var window = await OpenRepo();
        var pane = window.RepositoryPane;
        await WaitFor(() => pane.History.History.Commits.Count == 60, "history");
        window.UpdateLayout();
        pane.History.Scroll.Offset = new Vector(0, 640);
        Dispatcher.UIThread.RunJobs();

        window.Click("a.txt");
        Assert.True(window.Preview.IsVisible && !pane.IsVisible);
        await WaitFor(() => window.Preview.Message is null, "preview");
        window.Click("folder");
        Assert.True(pane.IsVisible && !window.Preview.IsVisible);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal(640, pane.History.Scroll.Offset.Y);
        window.Click("a.txt");
        window.Click("b.txt", RawInputModifiers.Control);
        Assert.True(pane.IsVisible);

        // Another folder of the same repository changes nothing.
        window.Tabs.Active!.Navigate(At(Path.Combine(Git.Repo, "folder")));
        await Loaded(window.Tabs.Active, At(Path.Combine(Git.Repo, "folder")));
        await Task.Delay(200);
        Dispatcher.UIThread.RunJobs();
        Assert.True(pane.IsVisible);
        Assert.Equal(640, pane.History.Scroll.Offset.Y);
    }

    [AvaloniaFact]
    public async Task Hidden_pane_reads_only_the_branch()
    {
        // The status bar would need the changes.
        Settings.Update(s => s with { ShowPreviewPane = false, StatusBar = new() { ShowChanges = false } });
        Git.Init().Commit("a");
        var window = await OpenRepo();
        await Task.Delay(400);
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.Repository.State is { History: null, Changes: null, Head: not null });

        window.Execute(AppCommand.TogglePreview);
        await Until(window, s => s is { History: not null, Changes: not null }, "history");
        Assert.True(window.RepositoryPane.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task Refused_repository_shows_what_git_says()
    {
        Git.Init().Commit("a");
        Git.Write(@".git\config", "[broken");
        var window = await OpenRepo();

        Assert.Contains("config", window.RepositoryPane.Message);
        Assert.False(window.CommandBar.Fetch.IsEnabled || window.CommandBar.Pull.IsEnabled || window.CommandBar.Push.IsEnabled);
        Click(window.CommandBar.Branch);
        Assert.Contains("config", window.ErrorText);
    }

    [AvaloniaFact]
    public async Task Without_git_the_folder_is_shown_as_usual()
    {
        Git.Init().Commit("a");
        Git.Environment["PATH"] = Git.Folder("empty");
        Shell.Restart();
        var window = await Shell.Open(At(Git.Repo));
        await ShowsItems(window, "a");
        await Task.Delay(300);
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.CommandBar.HasGit);
        Assert.Null(window.ErrorText);
        Assert.True(window.Preview.IsVisible);
    }

    [AvaloniaFact]
    public async Task F5_finds_a_new_repository()
    {
        var window = await Shell.Open(At(Git.Repo));
        await Task.Delay(200);
        Git.Init();
        window.Press(Key.F5);
        await WaitFor(() => window.CommandBar.HasGit, "the repository");
    }

    /// <summary>With the real mouse position, because something could lie on top.</summary>
    [AvaloniaFact]
    public async Task Everything_in_the_pane_can_be_clicked()
    {
        Git.Init().Commit("a", "first");
        Git.Commit("a", "second");
        Git.Write("b", "x");
        var window = await OpenRepo();
        var pane = window.RepositoryPane;
        await WaitFor(() => pane.History.History.Commits.Count == 2 && window.Repository.State!.Changes is { Count: 1 }, "history");
        void ClickOn(Control control)
        {
            window.UpdateLayout();
            window.Click(window.CenterOf(control));
        }

        ClickOn(pane.DeclinePictures);
        Assert.False(Settings.Current.ProfilePictures);
        window.UpdateLayout();
        window.Click(pane.History.TranslatePoint(pane.History.BoundsOf(1).Center, window)!.Value);
        Assert.Equal(1, pane.History.SelectedIndex);
        Assert.True(pane.History.IsFocused);

        ClickOn(window.Pane.ChangesButton);
        Assert.Equal(RepositoryView.Changes, window.Repository.View);
        window.UpdateLayout();
        var change = (GitChange)pane.Changes.List.Items[0]!;
        ClickOn(pane.Changes.TickOf(change)!);
        Assert.False(pane.Changes.TickOf(change)!.IsChecked);
        ClickOn(pane.Changes.TickOf(change)!);
        ClickOn(pane.Changes.Message);
        window.Type("message");
        ClickOn(pane.Changes.CommitButton);
        await WaitFor(() => window.Repository.State!.Changes is { Count: 0 }, "commit");
        ClickOn(window.Pane.HistoryButton);
        Assert.Equal(RepositoryView.History, window.Repository.View);

        Settings.Update(s => s with { StatusBar = new() { BranchPlace = BranchPlace.Both } });
        ClickOn(window.CommandBar.Branch);
        Assert.NotNull(window.CommandBar.OpenMenu);
    }

    // History

    [AvaloniaFact]
    public async Task History_can_be_used_with_the_keyboard()
    {
        Git.Init();
        for (var i = 0; i < 40; i++)
            Git.Git(Git.Repo, "commit", "-q", "--allow-empty", "-m", $"c{i}");
        Git.Git(Git.Repo, "tag", "v1");
        var window = await OpenRepo();
        var history = window.RepositoryPane.History;
        await WaitFor(() => history.History.Commits.Count == 40, "history");
        var peer = (HistoryAutomationPeer)ControlAutomationPeer.CreatePeerForElement(history);
        var root = (IRootProvider)ControlAutomationPeer.CreatePeerForElement(window);
        var announced = new List<string>();
        root.FocusChanged += (_, _) => announced.Add(root.GetFocus()?.GetName() ?? "");

        history.Focus();
        window.Press(Key.Down);
        Assert.Equal(0, history.SelectedIndex);
        window.Press(Key.Down);
        window.Press(Key.End);
        Assert.Equal(39, history.SelectedIndex);
        window.UpdateLayout();
        Assert.Contains(39, history.VisibleIndexes);
        window.Press(Key.PageUp);
        Assert.InRange(history.SelectedIndex, 1, 38);
        window.Press(Key.Home);
        window.Press(Key.Up);
        Assert.Equal(0, history.SelectedIndex);

        Assert.StartsWith("c39, Sam Example, ", announced[^1]);
        Assert.EndsWith("current branch main, v1", announced[^1]);
        var selected = Assert.Single(peer.GetSelection());
        Assert.Equal(1, selected.GetPositionInSet());
        Assert.InRange(peer.GetChildren().Count, 5, 30);

        // Keys for files must not reach the files from here.
        window.Press(Key.A, RawInputModifiers.Control);
        window.Press(Key.Delete);
        Assert.Empty(Shell.Requests);
    }

    [AvaloniaFact]
    public async Task Commits_in_view_stay_when_new_ones_arrive()
    {
        Git.Init();
        for (var i = 0; i < 60; i++)
            Git.Git(Git.Repo, "commit", "-q", "--allow-empty", "-m", $"c{i}");
        var window = await OpenRepo();
        var history = window.RepositoryPane.History;
        await WaitFor(() => history.History.Commits.Count == 60, "history");
        window.UpdateLayout();
        history.Scroll.Offset = new Vector(0, 650);
        Dispatcher.UIThread.RunJobs();
        var top = history.History.Commits[history.VisibleIndexes.First()].Id;

        Git.Commit("new");
        await WaitFor(() => history.History.Commits.Count == 61, "new commit");
        Assert.Equal(top, history.History.Commits[history.VisibleIndexes.First()].Id);
        Assert.Equal(682, history.Scroll.Offset.Y);
    }

    [AvaloniaTheory]
    [InlineData(320)]
    [InlineData(600)]
    public void Wide_graph_leaves_room_for_the_subjects(double width)
    {
        var commits = Enumerable.Range(0, 30).Select(i => new GitCommit($"c{i}", ["root"], "Sam", "", default, $"subject {i}")).ToList();
        var layout = new GraphLayout();
        var list = new HistoryList(Shell.Services.Portraits);
        var window = new Window { Width = width, Height = 400, Content = list.Scroll };
        window.Show();
        list.Show(new GitHistory(commits, [.. commits.Select(c => layout.Add(c.Id, c.Parents))], false), [], null, null, null);
        window.UpdateLayout();
        Assert.NotNull(window.CaptureRenderedFrame());
        Assert.InRange(list.GraphWidth, 60, width * 0.45);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Details_of_normal_first_and_merge_commits()
    {
        Git.Init();
        var first = Git.Commit("a", "first");
        Git.Git(Git.Repo, "switch", "-q", "-c", "other");
        Git.Commit("b");
        Git.Git(Git.Repo, "switch", "-q", "main");
        Git.Commit("a", "second\n\nwith a body");
        Git.Git(Git.Repo, "merge", "-q", "--no-ff", "-m", "merge", "other");
        var window = await OpenRepo();
        var (history, details) = (window.RepositoryPane.History, window.RepositoryPane.Details);
        await WaitFor(() => history.History.Commits.Count == 4, "history");
        Assert.False(details.IsVisible);

        async Task Shows(string subject, string expected)
        {
            history.Select(history.History.Commits.ToList().FindIndex(c => c.Subject == subject));
            await WaitFor(() => details.ShownText?.EndsWith(expected, StringComparison.Ordinal) == true, $"{subject}: {details.ShownText}");
            Assert.StartsWith(subject, details.ShownText);
        }

        await Shows("merge", "New b");
        await Shows("second", "Changed a");
        Assert.Contains("with a body", details.ShownText);
        await Shows("first", "New a");

        var copy = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(details).OfType<Button>().Single(b => Equals(b.Content, "Copy id"));
        Click(copy);
        string? copied = null;
        await WaitFor(() => (copied = window.Clipboard!.TryGetTextAsync().Result) is not null, "copied id");
        Assert.Equal(first, copied);
    }

    [AvaloniaTheory]
    [InlineData("Sam", "S")]
    [InlineData("sam van example", "SE")]
    [InlineData("\u5c71\u7530 \u592a\u90ce", "\u5c71\u592a")]
    [InlineData("\u00d8yvind", "\u00d8")]
    [InlineData("robin.test", "RT")]
    [InlineData("", "?")]
    [InlineData("()", "?")]
    public void Initials_come_from_the_name(string name, string expected) => Assert.Equal(expected, Portraits.Initials(name));

    [Fact]
    public void Colors_belong_to_authors()
    {
        Assert.Same(Portraits.ColorOf("Sam", "sam@example.com"), Portraits.ColorOf("Sam Example", " SAM@example.com"));
        Assert.Same(Portraits.ColorOf("Sam", ""), Portraits.ColorOf("Sam", ""));
        Assert.True(Enumerable.Range(0, 50).Select(i => Portraits.ColorOf("", $"{i}@example.com")).Distinct().Count() > 6);
    }

    // Pictures

    [AvaloniaFact]
    public async Task Pictures_are_requested_only_after_consent()
    {
        // One transparent pixel.
        Shell.Web.Picture = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");
        Git.Init().Commit("a");
        Git.Commit("b");
        var window = await OpenRepo();
        var pane = window.RepositoryPane;
        await WaitFor(() => pane.Offer.IsEffectivelyVisible, "the offer");
        window.CaptureRenderedFrame();
        await Task.Delay(200);
        Assert.Empty(Shell.Web.Asked);

        Click(pane.DeclinePictures);
        Assert.False(pane.Offer.IsVisible);
        window.CaptureRenderedFrame();
        await Task.Delay(200);
        Assert.Empty(Shell.Web.Asked);

        // The menu can still turn them on.
        Click(window.CommandBar.Branch);
        Click(window.CommandBar.OpenMenu!.Pictures);
        await WaitFor(() =>
        {
            window.CaptureRenderedFrame();
            return Shell.Web.Asked.Count > 0;
        }, "a request");
        var folder = Path.Combine(Path.GetDirectoryName(Shell.SessionFile)!, "avatars");
        await WaitFor(() => Directory.Exists(folder) && Directory.GetFiles(folder).Length == 1, "stored picture");
        Assert.Equal([$"https://gravatar.com/avatar/{Avatars.Hash("sam@example.com")}?s=64&d=404&r=g"], Shell.Web.Asked);

        Click(window.CommandBar.Branch);
        Click(window.CommandBar.OpenMenu!.Pictures);
        await WaitFor(() => !Directory.Exists(folder), "deleted pictures");
        window.CaptureRenderedFrame();
        await Task.Delay(200);
        Assert.Single(Shell.Web.Asked);
        Assert.False(Settings.Current.ProfilePictures);
    }
}

public sealed class RepositoryCommandTests : RepositoryTestBase
{
    // Changes

    [AvaloniaFact]
    public async Task Commit_takes_the_ticked_files()
    {
        Git.Init().Commit("a");
        Git.Write("a", "x");
        Git.Write("b", "x");
        Settings.Update(s => s with { RepositoryView = RepositoryView.Changes });
        var window = await OpenRepo();
        var view = window.RepositoryPane.Changes;
        await WaitFor(() => view.List.ItemCount == 2, "changes");
        window.UpdateLayout();
        Assert.Equal("Commit 2 files to main", view.CommitText);
        Assert.False(view.CommitButton.IsEnabled);
        view.Message.Text = "message";
        Assert.True(view.CommitButton.IsEnabled);

        var changes = view.List.Items.Cast<GitChange>().ToDictionary(c => c.Path);
        view.TickOf(changes["b"])!.IsChecked = false;
        Assert.Equal("Commit 1 file to main", view.CommitText);
        view.TickOf(changes["a"])!.IsChecked = false;
        Assert.False(view.CommitButton.IsEnabled);
        view.TickOf(changes["a"])!.IsChecked = true;

        // Unticked files stay so while others arrive.
        Git.Write("c", "x");
        await WaitFor(() => view.List.ItemCount == 3, "new change");
        Assert.Equal("Commit 2 files to main", view.CommitText);

        Click(view.CommitButton);
        await WaitFor(() => view.List.ItemCount == 1, "commit");
        Assert.Equal("a\nc", Git.Git(Git.Repo, "show", "--name-only", "--format="));
        Assert.True(string.IsNullOrEmpty(view.Message.Text));
        Assert.Equal("Commit 0 files to main", view.CommitText);

        File.Delete(Path.Combine(Git.Repo, "b"));
        await WaitFor(() => view.EmptyText == "There is nothing to commit.", "nothing left");
    }

    [AvaloniaFact]
    public async Task Message_is_kept_after_cancel_failure_and_leaving()
    {
        Git.Init().Commit("a");
        Git.Write("a", "x");
        Git.Hook("pre-commit", then: "echo not today >&2; exit 1");
        Settings.Update(s => s with { RepositoryView = RepositoryView.Changes });
        var window = await OpenRepo();
        var view = window.RepositoryPane.Changes;
        await WaitFor(() => view.List.ItemCount == 1, "changes");
        view.Message.Text = "message";

        Click(view.CommitButton);
        var question = await Dialog<ChoiceWindow>(window);
        Assert.Contains("pre-commit", Avalonia.Automation.AutomationProperties.GetHelpText(question));
        Assert.True(question.Answers[0].IsDefault);
        Click(question.Answers[2]);
        await WaitFor(() => window.OwnedWindows.Count == 0 && view.CommitButton.IsEnabled, "cancelled");
        Assert.Equal("message", view.Message.Text);

        Click(view.CommitButton);
        Click((await Dialog<ChoiceWindow>(window)).Answers[1]);
        await WaitFor(() => window.ErrorText?.Contains("not today", StringComparison.Ordinal) == true, "git's message");
        Assert.Equal("message", view.Message.Text);

        window.Tabs.Active!.Navigate(Shell.Folder);
        await WaitFor(() => window.Repository.State is null, "left");
        window.Tabs.Active.Navigate(At(Git.Repo));
        await WaitFor(() => view.List.ItemCount == 1 && view.Message.Text == "message", "the message again");
    }

    [AvaloniaFact]
    public async Task Listed_file_opens_in_its_folder()
    {
        Git.Init().Commit("a");
        Git.Write(@"deep\er\new.txt", "x");
        Settings.Update(s => s with { RepositoryView = RepositoryView.Changes });
        var window = await OpenRepo();
        var view = window.RepositoryPane.Changes;
        await WaitFor(() => view.List.ItemCount == 1, "changes");

        view.List.SelectedIndex = 0;
        view.OpenSelected();
        await WaitFor(() => window.Selected() == "new.txt", "selected file");
        Assert.Equal(At(Path.Combine(Git.Repo, @"deep\er")), window.Tabs.Active!.Location);
    }

    // Hooks

    [AvaloniaFact]
    public async Task Approval_lasts_until_it_is_withdrawn()
    {
        Git.Init().Commit("a");
        Git.Hook("post-checkout");
        Git.Git(Git.Repo, "branch", "one");
        var window = await OpenRepo();
        async Task SwitchTo(string branch, int? answer)
        {
            await WaitFor(() => window.Git.CanSwitch, "ready");
            var run = window.Git.Switch("refs/heads/" + branch);
            if (answer is { } index)
                Click((await Dialog<ChoiceWindow>(window)).Answers[index]);
            await WaitFor(() => run.IsCompleted, "end");
            Assert.Empty(window.OwnedWindows);
        }

        await SwitchTo("one", 0);
        Assert.Equal("", Git.Marks());
        await SwitchTo("main", 1);
        Assert.Equal("post-checkout", Git.Marks());

        Shell.Restart();
        window = await OpenRepo();
        Git.Hook("post-checkout", then: "echo changed >/dev/null");
        await SwitchTo("one", null);
        Assert.Equal("post-checkout", Git.Marks());
        await Until(window, s => s.Head!.Branch == "one", "branch");

        Git.Git(Git.Path, "clone", "-q", "repo", "copy");
        Assert.False(Settings.AreHooksApproved(Path.Combine(Git.Path, "copy")));

        Click(window.CommandBar.Branch);
        Click(window.CommandBar.OpenMenu!.Hooks);
        Assert.Empty(Settings.Current.HookRepositories);
        await SwitchTo("main", 0);
        Assert.Equal("", Git.Marks());
    }

    // Branches

    [AvaloniaFact]
    public async Task Branch_menu_filters_switches_and_creates()
    {
        var server = Git.Folder("server");
        Git.Init(server).Commit("a", repo: server);
        Git.Git(server, "branch", "feature/one");
        Git.Git(Git.Path, "clone", "-q", "server", "repo");
        Git.Git(Git.Repo, "branch", "local_name");
        var window = await OpenRepo();
        string Entries() => string.Join(' ', window.CommandBar.OpenMenu!.Branches.Items.Cast<BranchMenu.Entry>().Select(e => e.Text + (e.IsCurrent ? "*" : "")));

        Click(window.CommandBar.Branch);
        Assert.Equal("Local main* local_name Remote origin/feature/one", Entries());
        window.CommandBar.OpenMenu!.Filter.Text = "ONE";
        Assert.Equal("Remote origin/feature/one", Entries());
        var menu = window.CommandBar.OpenMenu!;
        menu.Choose(menu.Branches.Items.Cast<BranchMenu.Entry>().Last());
        await Until(window, s => s.Head!.Branch == "feature/one", "switched");
        Assert.Null(window.CommandBar.OpenMenu);

        await WaitFor(() => window.Git.CanSwitch, "ready");
        Click(window.CommandBar.Branch);
        Assert.Equal("Local feature/one* local_name main", Entries());
        Click(window.CommandBar.OpenMenu!.NewBranch);
        var input = await Dialog<InputWindow>(window);
        Assert.False(input.Yes.IsEnabled);
        input.Input.Text = "main";
        Click(input.Yes);
        await WaitFor(() => window.ErrorText == "There is already a branch named 'main'.", "the reason");

        var create = window.Git.CreateBranch();
        input = await Dialog<InputWindow>(window);
        input.Input.Text = "new";
        Click(input.Yes);
        await Until(window, s => s.Head!.Branch == "new", "created");
        await create;
    }

    // Tags. Only the test that needs FEX_PUSH_TESTS gets as far as a push.

    private string Tags() => Git.Git(Git.Repo, "for-each-ref", "--format=%(refname:strip=2) %(objectname)", "refs/tags");

    /// <summary>With a remote that knows the branch, and whose server does not exist.</summary>
    private string InitWithRemote(string name = "origin")
    {
        var id = Git.Init().Commit("a");
        Git.Git(Git.Repo, "remote", "add", name, Path.Combine(Git.Path, "missing"));
        Git.Git(Git.Repo, "update-ref", $"refs/remotes/{name}/main", id);
        return id;
    }

    /// <summary>The dialog closes before the key is released.</summary>
    private static void PressDown(Window dialog, Key key)
    {
        dialog.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task ChooseInMenu(ExplorerWindow window, Func<BranchMenu, Button> button)
    {
        await WaitFor(() => window.Git.CanTag, "ready");
        Click(window.CommandBar.Branch);
        Click(button(window.CommandBar.OpenMenu!));
    }

    [AvaloniaFact]
    public async Task New_version_is_suggested_and_explained()
    {
        // Nothing else shows the changes.
        Settings.Update(s => s with { ShowPreviewPane = false, StatusBar = new() { ShowChanges = false } });
        var id = InitWithRemote();
        Git.Git(Git.Repo, "tag", "v0.9.0");
        Git.Git(Git.Repo, "tag", "v0.10.0");
        Git.Write("a", "changed");
        var window = await OpenRepo();
        await Until(window, s => s.Remotes.Count == 1, "remote");

        await ChooseInMenu(window, m => m.NewVersion);
        var dialog = await Dialog<TagWindow>(window);
        Assert.Equal("0.10.1", dialog.Input.Text);
        Assert.Contains("The latest version is v0.10.0. There are no commits since then.", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialog).OfType<TextBlock>().Select(t => t.Text));
        Assert.Equal($"Creates v0.10.1 at {id[..7]} and pushes it to origin. This may start a release.", dialog.Consequence);
        Assert.Equal("Version, such as 0.1.0", Avalonia.Automation.AutomationProperties.GetName(dialog.Input));
        Assert.True(dialog.Push.IsDefault && !dialog.CreateOnly.IsVisible);
        await WaitFor(() => dialog.HasChanges, "the hint about changes");

        dialog.Input.Text = "0.11";
        Assert.False(dialog.Push.IsEnabled);
        Assert.StartsWith("Enter three numbers", dialog.Consequence);
        dialog.Input.Text = "v0.11.0";
        Assert.StartsWith("Creates v0.11.0 at", dialog.Consequence);
        PressDown(dialog, Key.Escape);
        await WaitFor(() => window.OwnedWindows.Count == 0, "cancelled");
        Assert.DoesNotContain("v0.11.0", Tags());
    }

    /// <summary>Starts a push, but to a folder that does not exist.</summary>
    [AvaloniaFact(
        Skip = "Starts a push. Set FEX_PUSH_TESTS=1 to allow it.", SkipType = typeof(GitSandbox), SkipUnless = nameof(GitSandbox.IsPushAllowed))]
    public async Task Failed_push_of_a_version_says_how_to_repeat_it()
    {
        var id = InitWithRemote();
        var window = await OpenRepo();
        await Until(window, s => s.Remotes.Count == 1, "remote");

        await ChooseInMenu(window, m => m.NewVersion);
        var dialog = await Dialog<TagWindow>(window);
        Assert.Equal("0.1.0", dialog.Input.Text);

        // The commit was fixed when the dialog opened.
        Git.Commit("b");
        await Until(window, s => s.Head!.Commit != id, "another commit");
        PressDown(dialog, Key.Enter);

        await WaitFor(() => window.ErrorText?.Contains("create 'v0.1.0' again", StringComparison.Ordinal) == true, "the reason");
        Assert.Equal($"v0.1.0 {id}", Tags());
    }

    [AvaloniaFact]
    public async Task Version_needs_a_pushed_commit_and_a_remote()
    {
        Git.Init().Commit("a");
        var window = await OpenRepo();
        Click(window.CommandBar.Branch);
        Assert.False(window.CommandBar.OpenMenu!.NewVersion.IsEnabled);
        Assert.True(window.CommandBar.OpenMenu.NewTag.IsEnabled);
        window.CommandBar.OpenMenu.Choose(new("main", "refs/heads/main", IsCurrent: true));

        Git.Git(Git.Repo, "remote", "add", "one", Path.Combine(Git.Path, "missing"));
        Git.Git(Git.Repo, "remote", "add", "two", Path.Combine(Git.Path, "missing"));
        await Until(window, s => s.Remotes.Count == 2, "remotes");
        await ChooseInMenu(window, m => m.NewVersion);
        Click((await Dialog<ChoiceWindow>(window)).Answers[2]);
        await WaitFor(() => window.OwnedWindows.Count == 0, "cancelled");

        await ChooseInMenu(window, m => m.NewVersion);
        Click((await Dialog<ChoiceWindow>(window)).Answers[1]);
        await WaitFor(() => window.OwnedWindows is [TagWindow], "the dialog");
        var dialog = (TagWindow)window.OwnedWindows[0];
        Assert.Contains("pushes it to two", dialog.Consequence);
        Click(dialog.Push);
        await WaitFor(() => window.ErrorText?.Contains("Push the branch first", StringComparison.Ordinal) == true, "the reason");
        Assert.Equal("", Tags());
    }

    [AvaloniaFact]
    public async Task Version_follows_from_the_commits()
    {
        InitWithRemote();
        Git.Git(Git.Repo, "tag", "v0.1.0");
        Git.Commit("a", "docs: nobody sees it");
        Git.Commit("a", "fix: repaired");
        Git.Commit("a", "feat: new");
        var window = await OpenRepo();
        await Until(window, s => s.Remotes.Count == 1, "remote");

        // A second click while the commits are read changes nothing.
        await WaitFor(() => window.Git.CanCreateVersion, "ready");
        _ = window.Git.CreateVersion();
        _ = window.Git.CreateVersion();
        var dialog = await Dialog<TagWindow>(window);
        await Task.Delay(200);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(window.OwnedWindows);

        Assert.Equal("0.2.0", dialog.Input.Text);
        var texts = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialog).OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("The latest version is v0.1.0. Since then: 1 feature, 1 fix and 1 other commit.", texts);
        Assert.Contains("Feature: new\nFix: repaired", texts);
        PressDown(dialog, Key.Escape);
    }

    [Theory]
    [InlineData("feat!", "The latest version is v1.0.0. Since then: 1 breaking change.")]
    [InlineData("fix fix", "The latest version is v1.0.0. Since then: 2 fixes.")]
    [InlineData("docs test", "The latest version is v1.0.0. Since then: 2 commits, but by their prefixes nothing that users notice.")]
    [InlineData("a b c", "The latest version is v1.0.0. Since then: 3 commits.")]
    [InlineData("fix a docs", "The latest version is v1.0.0. Since then: 1 fix and 2 other commits.")]
    public void Changes_are_summed_up(string types, string expected)
    {
        var changes = types.Split(' ').Select(t => VersionChange.Of($"{t}: x", "")).ToList();
        Assert.Equal(expected, TagWindow.Summary(VersionHistory.Of(TagVersion.Parse("1.0.0"), changes, [])));
    }

    [Fact]
    public void Long_list_of_changes_ends_somewhere()
    {
        var lines = TagWindow.Lines([.. Enumerable.Repeat(new VersionChange(ChangeKind.Fix, "x"), 150), new(ChangeKind.Breaking, "y")]);
        Assert.Equal(("Breaking: y", "and 51 more", 101), (lines[0], lines[^1], lines.Count));
    }

    [AvaloniaFact]
    public async Task Tag_can_stay_here()
    {
        var id = Git.Init().Commit("a");
        var window = await OpenRepo();
        await ChooseInMenu(window, m => m.NewTag);
        var dialog = await Dialog<TagWindow>(window);
        Assert.True(dialog.CreateOnly.IsDefault && !dialog.Push.IsVisible && !dialog.CreateOnly.IsEnabled);
        dialog.Input.Text = "one";
        Assert.Equal($"Creates one at {id[..7]}.", dialog.Consequence);
        PressDown(dialog, Key.Enter);
        await Until(window, s => s.References.Any(r => r is { Kind: GitReferenceKind.Tag, Name: "one" }), "the tag");
        Assert.Null(window.ErrorText);

        await ChooseInMenu(window, m => m.NewTag);
        dialog = await Dialog<TagWindow>(window);
        dialog.Input.Text = "ONE";
        Click(dialog.CreateOnly);
        await WaitFor(() => window.ErrorText == "There is already a tag named 'one'.", "the reason");
        Assert.Equal($"one {id}", Tags());
    }

    /// <summary>Cancels, so nothing is pushed.</summary>
    [AvaloniaFact]
    public async Task Pushing_a_tag_asks_about_the_remote_and_an_unpushed_commit()
    {
        Git.Init().Commit("a");
        foreach (var name in new[] { "one", "two" })
            Git.Git(Git.Repo, "remote", "add", name, Path.Combine(Git.Path, "missing"));
        var window = await OpenRepo();
        await Until(window, s => s.Remotes.Count == 2, "remotes");

        await ChooseInMenu(window, m => m.NewTag);
        var dialog = await Dialog<TagWindow>(window);
        dialog.Input.Text = "x";
        Assert.Contains("the remote you choose next", dialog.Consequence);
        Assert.True(dialog.CreateOnly.IsVisible);
        Click(dialog.Push);
        await WaitFor(() => window.OwnedWindows is [ChoiceWindow], "the remotes");
        Click(((ChoiceWindow)window.OwnedWindows[0]).Answers[0]);
        await WaitFor(() => window.OwnedWindows is [MessageWindow], "the question");
        Click(((MessageWindow)window.OwnedWindows[0]).No);
        await WaitFor(() => window.OwnedWindows.Count == 0 && window.Git.CanTag, "cancelled");
        Assert.Null(window.ErrorText);
        Assert.Equal("", Tags());
    }

    [AvaloniaFact]
    public async Task Older_commit_can_be_tagged()
    {
        var first = Git.Init().Commit("a", "first");
        Git.Commit("a", "second");
        var window = await OpenRepo();
        var (history, details) = (window.RepositoryPane.History, window.RepositoryPane.Details);
        await WaitFor(() => history.History.Commits.Count == 2, "history");
        history.Select(1);
        await WaitFor(() => details.ShownText?.EndsWith("New a", StringComparison.Ordinal) == true, "details");

        Click(details.TagButton!);
        var dialog = await Dialog<TagWindow>(window);
        dialog.Input.Text = "older";
        Click(dialog.CreateOnly);
        await Until(window, s => s.References.Any(r => r.Name == "older" && r.Commit == first), "the tag");
        var peer = (HistoryAutomationPeer)ControlAutomationPeer.CreatePeerForElement(history);
        await WaitFor(() => peer.GetSelection().Single().GetName().EndsWith("older", StringComparison.Ordinal), "its name in the history");

        // Not during an unfinished merge.
        Git.Git(Git.Repo, "switch", "-q", "-c", "other", first);
        Git.Commit("a");
        Git.TryGit(Git.Repo, "merge", "main");
        await WaitFor(() => !details.TagButton!.IsEnabled, "disabled");
        Git.Git(Git.Repo, "merge", "--abort");
        await WaitFor(() => details.TagButton!.IsEnabled, "enabled again");
    }

    [AvaloniaFact]
    public async Task Origin_is_shown_and_opens_in_the_browser()
    {
        Git.Init().Commit("a");
        var window = await OpenRepo();
        Click(window.CommandBar.Branch);
        Assert.Null(window.CommandBar.OpenMenu!.Origin);

        Git.Git(Git.Repo, "remote", "add", "origin", "git@github.com:Some-org/fex.git");
        await Until(window, s => s.Origin is not null, "origin");
        Click(window.CommandBar.Branch);
        var origin = window.CommandBar.OpenMenu!.Origin!;
        Assert.Contains("github.com/Some-org/fex", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(origin).OfType<TextBlock>().Select(t => t.Text));
        Click(origin);

        await WaitFor(() => Shell.Websites.Count == 1, "the website");
        Assert.Equal("https://github.com/Some-org/fex", Shell.Websites[0].AbsoluteUri);
        Assert.Null(window.CommandBar.OpenMenu);
    }

    // Pull

    [AvaloniaFact]
    public async Task Pull_with_conflicts_can_be_aborted()
    {
        var server = Git.Folder("server");
        Git.Init(server).Commit("a", repo: server);
        Git.Git(Git.Path, "clone", "-q", "server", "repo");
        Git.Commit("a", repo: server);
        var own = Git.Commit("a");
        Git.Git(Git.Repo, "config", "--global", "pull.rebase", "false");
        var window = await OpenRepo();
        var pane = window.RepositoryPane;

        Click(window.CommandBar.Pull);
        await WaitFor(() => pane.ConflictTitle == "Pull stopped: 1 file has conflicts", $"the conflict");
        Assert.Equal(RepositoryView.Changes, window.Repository.View);
        await WaitFor(() => pane.AbortButton.IsEnabled, "ready");
        Assert.False(window.CommandBar.Pull.IsEnabled || window.Git.CanSwitch);
        pane.Changes.Message.Text = "x";
        Assert.False(pane.Changes.CommitButton.IsEnabled);

        Click(pane.AbortButton);
        Click((await Dialog<MessageWindow>(window)).Yes);
        await WaitFor(() => pane.ConflictTitle is null && window.CommandBar.Pull.IsEnabled, "aborted");
        Assert.Equal(own, Git.Git(Git.Repo, "rev-parse", "HEAD"));
    }

    [AvaloniaFact]
    public async Task Merge_can_be_finished_in_a_terminal()
    {
        Git.Init().Commit("a");
        Git.Git(Git.Repo, "switch", "-q", "-c", "other");
        Git.Commit("a");
        Git.Git(Git.Repo, "switch", "-q", "main");
        Git.Commit("a");
        Git.TryGit(Git.Repo, "merge", "other");
        var window = await OpenRepo();
        var pane = window.RepositoryPane;
        await WaitFor(() => pane.ConflictTitle == "Merge unfinished: 1 file has conflicts", "the conflict");
        Assert.False(window.CommandBar.Pull.IsEnabled);

        Git.Commit("a", "merged");
        await WaitFor(() => pane.ConflictTitle is null && window.CommandBar.Pull.IsEnabled, "finished");
    }

    /// <summary>Cancels, so nothing is pushed.</summary>
    [AvaloniaFact]
    public async Task Push_asks_for_one_of_several_remotes()
    {
        Git.Init().Commit("a");
        Git.Git(Git.Repo, "remote", "add", "one", "https://example.invalid/one.git");
        Git.Git(Git.Repo, "remote", "add", "two", "https://example.invalid/two.git");
        var window = await OpenRepo();
        await Until(window, s => s.Remotes.Count == 2, "remotes");

        Click(window.CommandBar.Push);
        var question = await Dialog<ChoiceWindow>(window);
        Assert.Equal(["one", "two", "Cancel"], question.Answers.Select(a => ((TextBlock)a.Content!).Text));
        Click(question.Answers[2]);
        await WaitFor(() => window.OwnedWindows.Count == 0 && window.CommandBar.Push.IsEnabled, "cancelled");
        Assert.Null(window.ErrorText);
    }

    // Running commands

    [AvaloniaFact]
    public async Task Running_command_is_shown_in_every_window_and_can_be_cancelled()
    {
        using var server = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        server.Start();
        Git.Init().Commit("a");
        var port = ((System.Net.IPEndPoint)server.LocalEndpoint).Port;
        Git.Git(Git.Repo, "remote", "add", "origin", $"http://localhost:{port}/x");
        Settings.Update(s => s with { StatusBar = new() { ShowProgress = false } });
        var window = await OpenRepo();
        var other = await OpenRepo();

        Click(window.CommandBar.Fetch);
        await WaitFor(() => window.Activity.Texts.Contains("Fetching...") && other.Activity.Texts.Contains("Fetching..."), "activity");
        Assert.False(other.CommandBar.Fetch.IsEnabled);
        window.Tabs.Active!.Navigate(Shell.Folder);
        await Loaded(window.Tabs.Active, Shell.Folder);
        Click(other.Activity.CancelButtons.Single());
        await WaitFor(() => other.CommandBar.Fetch.IsEnabled && !other.Activity.IsVisible, "cancelled");
        Assert.Null(window.ErrorText);
    }

    [AvaloniaFact]
    public async Task Failure_is_shown_without_the_password()
    {
        Git.Init().Commit("a");
        using var server = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        server.Start();
        var port = ((System.Net.IPEndPoint)server.LocalEndpoint).Port;
        Git.Git(Git.Repo, "remote", "add", "origin", $"http://sam:secret@localhost:{port}/x");
        var window = await OpenRepo();

        // Whoever connects gets no answer.
        Click(window.CommandBar.Fetch);
        using (var client = await server.AcceptTcpClientAsync())
            await client.GetStream().ReadExactlyAsync(new byte[1]);
        await WaitFor(() => window.ErrorText is not null, "git's message");
        Assert.Contains($"localhost:{port}/x", window.ErrorText);
        Assert.DoesNotContain("secret", window.ErrorText);
    }

    // Pasted addresses

    /// <summary>Git gets the content from a local folder instead of the server that the address names.</summary>
    private void Redirect(string address, string folder) =>
        Git.Git(Git.Path, "config", "--global", $"url.{folder.Replace('\\', '/')}.insteadOf", address);

    private static async Task PasteText(ExplorerWindow window, string text)
    {
        await window.Clipboard!.SetTextAsync(text);
        window.List.Focus();
        window.Press(Key.V, RawInputModifiers.Control);
    }

    [AvaloniaTheory]
    [InlineData("git@github.com:Leberkas-org/fex.git", false)]
    [InlineData("https://github.com/Leberkas-org/fex.git", false)]
    [InlineData("https://github.com/Leberkas-org/fex.git", true)]
    public async Task Pasted_address_is_cloned_and_opened(string address, bool inAddressBar)
    {
        var server = Git.Folder("server");
        Git.Init(server).Commit("readme", repo: server);
        Redirect(address, server);
        var target = Git.Folder("projects");
        var window = await Shell.Open(At(target));

        if (inAddressBar)
        {
            window.Execute(AppCommand.EditAddress);
            window.Address.Editor.Text = address;
            window.Press(Key.Enter);
        }
        else
        {
            await PasteText(window, address);
        }

        await WaitFor(() => window.Tabs.Active!.Location.Equals(At(Path.Combine(target, "fex"))) || window.ErrorText is not null, "the clone");
        Assert.Null(window.ErrorText);
        await ShowsItems(window, "readme");
        await Until(window, s => s.Origin == address, "origin");

        // A second time there is a folder of that name.
        window.Tabs.Active!.Navigate(At(target));
        await Loaded(window.Tabs.Active, At(target));
        await PasteText(window, address);
        await WaitFor(() => window.ErrorText?.Contains("already a folder", StringComparison.Ordinal) == true, "the reason");
    }

    [AvaloniaFact]
    public async Task Clone_can_be_cancelled_and_other_text_does_nothing()
    {
        using var server = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        server.Start();
        var target = Git.Folder("projects");
        Settings.Update(s => s with { StatusBar = new() { ShowProgress = false } });
        var window = await Shell.Open(At(target));
        await PasteText(window, "just a note");
        await PasteText(window, $"http://localhost:{((System.Net.IPEndPoint)server.LocalEndpoint).Port}/fex.git");

        await WaitFor(() => window.Activity.Texts.SingleOrDefault() == "Cloning fex...", "activity");
        Click(window.Activity.CancelButtons.Single());
        await WaitFor(() => Shell.Services.Clones.Running.Count == 0, "cancelled");
        Assert.Empty(Directory.GetFileSystemEntries(target));
        Assert.Null(window.ErrorText);
    }

    [AvaloniaFact]
    public async Task Unfinished_clone_is_deleted_when_the_app_ends()
    {
        using var server = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        server.Start();
        var target = Git.Folder("projects");
        var window = await Shell.Open(At(target));
        await PasteText(window, $"http://localhost:{((System.Net.IPEndPoint)server.LocalEndpoint).Port}/fex.git");
        await WaitFor(() => Directory.Exists(Path.Combine(target, "fex")), "the new folder");

        window.Close();
        Shell.Restart();
        Assert.Empty(Directory.GetFileSystemEntries(target));
    }

    [AvaloniaFact]
    public async Task Files_in_the_clipboard_come_first()
    {
        var file = Shell.Temp.File("a.txt");
        Shell.SetForeignClipboard(new([file], false));
        Shell.Temp.Folder("target");
        var window = await Shell.Open(At(Path.Combine(Shell.Temp.Path, "target")));
        await PasteText(window, "git@github.com:Leberkas-org/fex.git");
        await ShowsItems(window, "a.txt");
        Assert.Empty(Shell.Services.Clones.Running);
    }

    [AvaloniaFact]
    public async Task Pasted_address_becomes_origin_after_a_question()
    {
        const string first = "git@github.com:Leberkas-org/fex.git", second = "https://github.com/Leberkas-org/fex.git";
        Git.Init().Commit("a");
        var window = await OpenRepo();

        await PasteText(window, first);
        Click((await Dialog<MessageWindow>(window)).No);
        await WaitFor(() => window.OwnedWindows.Count == 0);
        Assert.Equal("", Git.Git(Git.Repo, "remote"));

        await PasteText(window, first);
        Click((await Dialog<MessageWindow>(window)).Yes);
        await Until(window, s => s is { Origin: first, Running: null }, "added");

        await PasteText(window, second);
        var question = await Dialog<MessageWindow>(window);
        Assert.Contains(first, ((TextBlock)((StackPanel)question.Content!).Children[0]).Text);
        Click(question.Yes);
        await Until(window, s => s is { Origin: second, Running: null }, "replaced");

        await PasteText(window, second);
        await WaitFor(() => window.ErrorText?.Contains("already is the origin", StringComparison.Ordinal) == true, "the note");
        Assert.Equal([".git"], Directory.GetDirectories(Git.Repo).Select(Path.GetFileName));
    }
}
