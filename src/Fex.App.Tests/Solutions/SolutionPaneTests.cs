using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fex.App.Git;
using Fex.App.Solutions;
using Fex.App.Tests.Git;
using Fex.App.Windows;
using Microsoft.Extensions.DependencyInjection;
using Location = Fex.Core.Navigation.Location;
using static Fex.App.Tests.TestShell;

namespace Fex.App.Tests.Solutions;

public sealed class SolutionPaneTests : RepositoryTestBase
{
    private const string Net10 = "<TargetFramework>net10.0</TargetFramework>";

    private string Root => Shell.Temp.Path;

    private static void WriteAt(string folder, string name, string text)
    {
        var path = Path.Combine(folder, name.Replace('/', '\\'));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static string Project(string properties, params string[] items) =>
        $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>{properties}</PropertyGroup><ItemGroup>{string.Concat(items)}</ItemGroup></Project>";

    private static string Uses(string name) => $"<ProjectReference Include=\"..\\{name}\\{name}.csproj\" />";

    private static string Package(string name, string version) => $"<PackageReference Include=\"{name}\" Version=\"{version}\" />";

    /// <summary>App uses Core and a package, Core and Loop use each other, and Tests uses App.</summary>
    private void WriteSolution(string folder, string name = "All.slnx")
    {
        WriteAt(folder, "global.json", "{ \"sdk\": { \"version\": \"10.0.405\" } }");
        WriteAt(folder, "src/App/App.csproj", Project("<OutputType>WinExe</OutputType><TargetFramework>net10.0-windows10.0.22000.0</TargetFramework>", Uses("Core"), Package("Avalonia", "12.2.2")));
        WriteAt(folder, "src/Core/Core.csproj", Project(Net10, Uses("Loop"), Package("Akka", "1.6.0"), Package("Avalonia.Fonts", "3")));
        WriteAt(folder, "src/Loop/Loop.csproj", Project("<TargetFrameworks>net8.0;net10.0</TargetFrameworks>", Uses("Core")));
        WriteAt(folder, "src/Empty/Empty.csproj", Project(Net10));
        WriteAt(folder, "src/Broken/Broken.csproj", "<Project><Oops></Project>");
        WriteAt(folder, "src/App.Tests/App.Tests.csproj", Project(Net10 + "<IsTestProject>true</IsTestProject>", Uses("App")));
        WriteAt(folder, "src/App/Views/x.txt", "x");
        WriteAt(folder, name, """
            <Solution>
              <Folder Name="/Tests/"><Project Path="src/App.Tests/App.Tests.csproj" /></Folder>
              <Folder Name="/Tests/Old/"><Project Path="src/Gone/Gone.csproj" /></Folder>
              <Project Path="src/App/App.csproj" /><Project Path="src/Core/Core.csproj" /><Project Path="src/Loop/Loop.csproj" />
              <Project Path="src/Empty/Empty.csproj" /><Project Path="src/Broken/Broken.csproj" />
            </Solution>
            """);
    }

    private static SolutionPane PaneOf(ExplorerWindow window) => window.Pane.Solution;

    /// <summary>Such as "Tests 2 v" or "  Old 1 v", with "v" for unfolded, "&gt;" for folded and "*" for the open project.</summary>
    private static string[] Rows(ExplorerWindow window) => [.. PaneOf(window).Tree.Rows.Select(r =>
        $"{new string(' ', r.Depth)}{r.Text.Title} {r.Text.Version}{(r.Text.Type.Length > 0 ? " " + r.Text.Type : "")}{(r.Text.CanExpand ? r.Text.IsExpanded ? " v" : " >" : "")}{(r.Text.IsCurrent ? " *" : "")}")];

    private static SolutionRow RowOf(ExplorerWindow window, string title, int depth = -1) =>
        PaneOf(window).Tree.Rows.First(r => r.Text.Title == title && (depth < 0 || r.Depth == depth));

    private async Task<ExplorerWindow> OpenSolution(string folder)
    {
        var window = await Shell.Open(At(folder));
        await Read(window);
        return window;
    }

    private static Task Read(ExplorerWindow window) => WaitFor(() => window.Solutions.State?.Solution is not null && window.Pane.IsVisible, "a solution");

    /// <summary>A click on the arrow, or else on the name.</summary>
    private static void ClickRow(ExplorerWindow window, SolutionRow row, bool onArrow = false)
    {
        var tree = PaneOf(window).Tree;
        tree.ScrollIntoView(row);
        Dispatcher.UIThread.RunJobs();
        var container = tree.ContainerFromItem(row)!;
        window.Click(container.TranslatePoint(new(3 + 2 + row.Depth * 14 + (onArrow ? 10 : 55), container.Bounds.Height / 2), window)!.Value);
    }

    private static readonly string[] Start =
    [
        "Tests 2 v", " Old 1 v", "  Gone missing", " App.Tests net10.0 tests >", "App net10.0-windows app >", "Broken damaged",
        "Core net10.0 library >", "Empty net10.0 library", "Loop net8.0, net10.0 library >",
    ];

    [AvaloniaFact]
    public async Task Solution_outside_of_a_repository()
    {
        WriteSolution(Root);
        var window = await OpenSolution(Root);
        Assert.Equal((true, false, false), (window.Pane.SolutionButton.IsVisible, window.Pane.HistoryButton.IsVisible, window.Pane.ChangesButton.IsVisible));
        Assert.True(PaneOf(window).IsEffectivelyVisible && window.Pane.SolutionButton.IsChecked == true && !window.Preview.IsVisible);
        Assert.Equal(Start, Rows(window));
        Assert.Equal(("All", "SDK 10.0.405", null), (PaneOf(window).Title, PaneOf(window).SdkText, PaneOf(window).DetailsText));
        Assert.Contains("does not exist", RowOf(window, "Gone").Text.Hint);
        Assert.StartsWith("Broken.csproj: ", RowOf(window, "Broken").Text.Hint);

        // A file has the pane for itself.
        window.Click("All.slnx");
        await WaitFor(() => window.Preview.IsVisible && !window.Pane.IsVisible, "the preview");
        window.Press(Key.Escape);
        await WaitFor(() => window.Pane.IsVisible, "the solution again");
        Assert.Equal(Start, Rows(window));
    }

    [AvaloniaFact]
    public async Task No_solution()
    {
        var window = await Shell.Open();
        await WaitFor(() => window.Solutions.IsKnown && window.Repository.IsKnown, "an answer");
        Assert.False(window.Pane.IsVisible);
        Assert.True(window.Preview.IsVisible);
        window.Tabs.Active!.Navigate(Location.ThisPc);
        await Loaded(window.Tabs.Active, Location.ThisPc);
        Assert.False(window.Pane.IsVisible);
    }

    [AvaloniaFact]
    public async Task Hidden_pane_reads_nothing()
    {
        WriteSolution(Root);
        Settings.Update(s => s with { ShowPreviewPane = false });
        var window = await Shell.Open();
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Equal((null, false), (window.Solutions.State, window.Solutions.IsKnown));
        window.Execute(AppCommand.TogglePreview);
        await Read(window);

        // Changes are only read once it is visible again.
        window.Execute(AppCommand.TogglePreview);
        var before = window.Solutions.State;
        WriteAt(Root, "src/Empty/Empty.csproj", Project(Net10, Package("New", "1")));
        await Task.Delay(500, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(before, window.Solutions.State);
        window.Execute(AppCommand.TogglePreview);
        await WaitFor(() => RowOf(window, "Empty").Text.CanExpand, "the change");
    }

    [AvaloniaFact]
    public async Task Fold_and_unfold()
    {
        WriteSolution(Root);
        var window = await OpenSolution(Root);
        ClickRow(window, RowOf(window, "App"), onArrow: true);
        Assert.Equal(["App net10.0-windows app v", " Projects 1 v", "  Core net10.0 library >", " Packages 1 v", "  Avalonia 12.2.2", "Broken damaged"], Rows(window)[4..10]);
        Assert.Equal(At(Root), window.Tabs.Active!.Location);

        // Step by step, also in a circle.
        ClickRow(window, RowOf(window, "Core", 2), onArrow: true);
        ClickRow(window, RowOf(window, "Loop", 4), onArrow: true);
        Assert.Contains("      Core net10.0 library >", Rows(window));
        Assert.Contains("    Akka 1.6.0", Rows(window));
        ClickRow(window, RowOf(window, "Packages", 1));
        Assert.DoesNotContain("  Avalonia 12.2.2", Rows(window));
        ClickRow(window, RowOf(window, "Tests"), onArrow: true);
        Assert.Equal(["Tests 2 >", "App net10.0-windows app v"], Rows(window)[..2]);
        ClickRow(window, RowOf(window, "App"), onArrow: true);
        Assert.Equal(["Tests 2 >", .. Start[4..]], Rows(window));

        // It is as before when the user comes back.
        window.Tabs.Active!.Navigate(Location.ThisPc);
        await Loaded(window.Tabs.Active, Location.ThisPc);
        Assert.False(window.Pane.IsVisible);
        window.Tabs.Active.GoBack();
        await Read(window);
        Assert.Equal("Tests 2 >", Rows(window)[0]);
    }

    [AvaloniaFact]
    public async Task Search_for_projects_and_packages()
    {
        WriteSolution(Root);
        var window = await OpenSolution(Root);
        ClickRow(window, RowOf(window, "Old"), onArrow: true);
        var before = Rows(window);
        var pane = PaneOf(window);
        pane.Search.Text = "avalonia";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(
            ["App net10.0-windows app v", " Packages 1 v", "  Avalonia 12.2.2", "Core net10.0 library v", " Packages 1 v", "  Avalonia.Fonts 3"], Rows(window));

        // Folding in a result is not remembered.
        ClickRow(window, RowOf(window, "App"), onArrow: true);
        Assert.Equal("App net10.0-windows app >", Rows(window)[0]);
        pane.Search.Text = "app";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Tests 1 v", " App.Tests net10.0 tests >", "App net10.0-windows app >"], Rows(window));
        pane.Search.Text = "nowhere";
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(Rows(window));
        Assert.Equal("No project or package contains \"nowhere\".", pane.Message);
        pane.Search.Text = "";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(before, Rows(window));
        Assert.Null(pane.Message);
    }

    [AvaloniaFact]
    public async Task Open_projects()
    {
        WriteSolution(Root);

        // The tree must stay even if a project has a solution of its own.
        WriteAt(Root, "src/Core/Inner.slnx", "<Solution />");
        var window = await OpenSolution(Root);
        var tab = window.Tabs.Active!;
        ClickRow(window, RowOf(window, "App"), onArrow: true);
        ClickRow(window, RowOf(window, "Core", 2));
        await Loaded(tab, At(Path.Combine(Root, @"src\Core")));
        await WaitFor(() => window.Solutions.Current?.Name == "Core", "the open project");
        Assert.Equal("  Core net10.0 library > *", Rows(window)[6]);
        Assert.Empty(tab.Selection.Selected);
        Assert.Equal("Core\nnet10.0\nKind: library\nUsed by", PaneOf(window).DetailsText);
        Assert.Equal(["App", "Loop"], PaneOf(window).Users.Select(b => ((TextBlock)b.Content!).Text));
        await WaitFor(() => window.Solutions.State!.Choices.Count == 2, "the other solution");
        Assert.EndsWith("All.slnx", window.Solutions.State!.Path);

        // The user of a project is shown even if its folder is folded.
        window.Tabs.Active!.Navigate(At(Path.Combine(Root, @"src\App\Views")));
        await WaitFor(() => window.Solutions.Current?.Name == "App", "the project around the folder");
        Assert.StartsWith("App\nnet10.0-windows10.0.22000.0\nKind: app\n", PaneOf(window).DetailsText);
        ClickRow(window, RowOf(window, "Tests"), onArrow: true);
        PaneOf(window).Search.Text = "Core";
        Click(PaneOf(window).Users.Single());
        await Loaded(tab, At(Path.Combine(Root, @"src\App.Tests")));
        await WaitFor(() => window.Solutions.Current?.Name == "App.Tests", "the user");
        Assert.Contains(" App.Tests net10.0 tests > *", Rows(window));
        Assert.Equal("App.Tests", (PaneOf(window).Tree.SelectedItem as SolutionRow)?.Text.Title);
        Assert.EndsWith("Not used by other projects", PaneOf(window).DetailsText);

        tab.GoBack();
        await Loaded(tab, At(Path.Combine(Root, @"src\App\Views")));
        tab.Navigate(At(Path.Combine(Root, "src")));
        await WaitFor(() => window.Solutions.Current is null && PaneOf(window).DetailsText is null, "no project");
        Assert.DoesNotContain(Rows(window), r => r.EndsWith('*'));

        // Nothing happens for a project that is not there.
        ClickRow(window, RowOf(window, "Gone"));
        Assert.Equal(At(Path.Combine(Root, "src")), tab.Location);
    }

    [AvaloniaFact]
    public async Task Project_outside_of_the_folder_of_the_solution()
    {
        WriteAt(Root, "Far/Far.csproj", Project(Net10));
        WriteAt(Root, "Inner/All.slnx", "<Solution><Project Path=\"../Far/Far.csproj\" /></Solution>");
        var window = await OpenSolution(Path.Combine(Root, "Inner"));
        ClickRow(window, RowOf(window, "Far"));
        await Loaded(window.Tabs.Active!, At(Path.Combine(Root, "Far")));
        await WaitFor(() => window.Solutions.Current?.Name == "Far", "the project");
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Far net10.0 library *"], Rows(window));

        // The solution belongs to no other folder there.
        window.Tabs.Active!.Navigate(At(Root));
        await WaitFor(() => window.Solutions.State is null && !window.Pane.IsVisible, "no solution");
    }

    [AvaloniaFact]
    public async Task Unknown_and_conditional_values()
    {
        WriteAt(Root, "A/A.csproj", Project(
            "<TargetFramework>$([X]::Y())</TargetFramework><OutputType>$([X]::Y())</OutputType>", "<PackageReference Include=\"Maybe\" Version=\"1\" Condition=\"$([X]::Y())\" />",
            "<PackageReference Include=\"Some\" Version=\"$([X]::Y())\" />", "<PackageReference Include=\"Never\" Version=\"1\" Condition=\"false\" />"));
        WriteAt(Root, "All.slnx", "<Solution><Project Path=\"A/A.csproj\" /></Solution>");
        var window = await OpenSolution(Path.Combine(Root, "A"));
        ClickRow(window, RowOf(window, "A"), onArrow: true);
        Assert.Equal(["A unknown unknown v *", " Packages 2 v", "  Maybe 1", "  Some unknown"], Rows(window));
        Assert.Equal([true, false], PaneOf(window).Tree.Rows.Skip(2).Select(r => r.Text.IsConditional));
        Assert.StartsWith("A\nUnknown .NET version\nUnknown kind\n", PaneOf(window).DetailsText);
    }

    [AvaloniaFact]
    public async Task Changed_shared_file()
    {
        WriteAt(Root, "A/A.csproj", Project(""));
        WriteAt(Root, "All.slnx", "<Solution><Project Path=\"A/A.csproj\" /></Solution>");
        var window = await OpenSolution(Root);
        Assert.Equal(["A unknown library"], Rows(window));
        WriteAt(Root, "Directory.Build.props", $"<Project><PropertyGroup>{Net10}</PropertyGroup></Project>");
        await WaitFor(() => Rows(window)[0] == "A net10.0 library", "the new file");
        WriteAt(Root, "Directory.Build.props", "<Project><PropertyGroup><TargetFramework>net9.0</TargetFramework></PropertyGroup></Project>");
        await WaitFor(() => Rows(window)[0] == "A net9.0 library", "the change");
    }

    [AvaloniaFact]
    public async Task Choose_another_solution()
    {
        WriteSolution(Root, "B.slnx");
        WriteAt(Root, "a.slnx", "<Solution><Project Path=\"src/Core/Core.csproj\" /></Solution>");
        WriteAt(Root, "Bad.slnx", "<Solution>");
        var window = await OpenSolution(Root);
        var pane = PaneOf(window);
        Assert.Null(pane.Title);
        Assert.Equal(["a.slnx", "B.slnx", "Bad.slnx"], pane.Choice.Items.Cast<string>().Select(Path.GetFileName));
        Assert.Equal(["Core net10.0 library >"], Rows(window));
        pane.Choice.SelectedIndex = 1;
        await WaitFor(() => window.Solutions.State is { Solution: not null, Path: var p } && p.EndsWith("B.slnx", StringComparison.Ordinal), "the other one");
        Assert.Equal(Start, Rows(window));

        // The choice stays, and so does one that cannot be read.
        window.Tabs.Active!.Navigate(Location.ThisPc);
        await Loaded(window.Tabs.Active, Location.ThisPc);
        window.Tabs.Active.GoBack();
        await Read(window);
        Assert.Equal(1, pane.Choice.SelectedIndex);
        pane.Choice.SelectedIndex = 2;
        await WaitFor(() => pane.Message?.StartsWith("This solution cannot be read.\n\nBad.slnx: ", StringComparison.Ordinal) == true, "the reason");
        Assert.Empty(Rows(window));
    }

    [AvaloniaFact]
    public async Task Changes_appear_and_the_tree_stays()
    {
        WriteSolution(Root);
        for (var i = 0; i < 60; i++)
            WriteAt(Root, $"many/P{i:00}/P{i:00}.csproj", Project(Net10));
        WriteAt(Root, "All.slnx", $"<Solution><Project Path=\"src/App/App.csproj\" />{string.Concat(Enumerable.Range(0, 60).Select(i => $"<Project Path=\"many/P{i:00}/P{i:00}.csproj\" />"))}</Solution>");
        var window = await OpenSolution(Root);
        var pane = PaneOf(window);
        ClickRow(window, RowOf(window, "App"), onArrow: true);
        ClickRow(window, RowOf(window, "Packages"));
        pane.Scroll!.Offset = new(0, 400);
        await WaitFor(() => window.Solutions.Draft.Offset > 300, "the scroll position");
        var offset = pane.Scroll.Offset.Y;
        WriteAt(Root, "many/P59/P59.csproj", Project(Net10, Package("Added", "1.0")));
        await WaitFor(() => RowOf(window, "P59").Text.CanExpand, "the package");
        Assert.Equal(offset, pane.Scroll.Offset.Y);
        Assert.Equal(" Packages 1 >", Rows(window)[3]);

        // Selecting a file and coming back leaves it there as well.
        window.Click("All.slnx");
        window.Press(Key.Escape);
        await WaitFor(() => pane.IsEffectivelyVisible, "the tree");
        Assert.Equal(offset, pane.Scroll.Offset.Y);

        // So does another solution in between.
        window.Tabs.Active!.Navigate(Location.ThisPc);
        await Loaded(window.Tabs.Active, Location.ThisPc);
        window.Tabs.Active.GoBack();
        await Read(window);
        await WaitFor(() => pane.Scroll.Offset.Y == offset, "the scroll position again");

        // F5 reads what cannot be watched.
        var solution = window.Solutions.State!.Solution;
        window.Press(Key.F5);
        await WaitFor(() => window.Solutions.State!.Solution != solution, "a new reading");
        Assert.Equal(offset, pane.Scroll.Offset.Y);
        File.Delete(Path.Combine(Root, "All.slnx"));
        await WaitFor(() => window.Solutions.State is null && !window.Pane.IsVisible, "no solution");
    }

    [AvaloniaFact]
    public async Task Folder_of_a_shown_solution_can_be_renamed()
    {
        var folder = Path.Combine(Root, "Inner");
        WriteSolution(folder);
        var window = await OpenSolution(folder);
        window.Tabs.Add(Shell.Services.OpenTab(At(Root)), activate: false);
        Directory.Move(folder, Path.Combine(Root, "Renamed"));
        Assert.False(Directory.Exists(folder));
    }

    [AvaloniaFact]
    public async Task Only_the_last_solution_is_shown()
    {
        WriteSolution(Path.Combine(Root, "One"));
        WriteAt(Root, "Two/Two.slnx", "<Solution />");
        var window = await OpenSolution(Path.Combine(Root, "One"));
        var shown = new List<string?>();
        window.Solutions.Changed += () => shown.Add(window.Solutions.State?.Solution?.Name);
        window.Solutions.Refresh();
        window.Tabs.Active!.Navigate(At(Path.Combine(Root, "Two")));
        await WaitFor(() => window.Solutions.State?.Solution?.Name == "Two", "the second one");
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Two", window.Solutions.State!.Solution!.Name);
        Assert.Equal("The solution has no projects.", PaneOf(window).Message);
        Assert.DoesNotContain("One", shown.SkipWhile(s => s != null).Skip(1));
    }

    [AvaloniaFact]
    public async Task Wide_scroll_bar_covers_no_text()
    {
        Git.Init();
        WriteSolution(Git.Repo);
        for (var i = 0; i < 40; i++)
            WriteAt(Git.Repo, $"new/{i}.txt", "x");
        Settings.Update(s => s with { WindowHeight = 420, PrefersSolution = true });
        var window = await OpenSolution(Path.Combine(Git.Repo, "src/Core".Replace('/', '\\')));
        await WaitFor(() => PaneOf(window).DetailsText is not null, "the details");
        Check(PaneOf(window), "net10.0", "Used by");

        await WaitFor(() => window.Pane.ChangesButton.IsEffectivelyVisible, "the button for the changes");
        Click(window.Pane.ChangesButton);
        await WaitFor(() => window.RepositoryPane.Changes.List.ItemCount > 30, "the changes");
        Check(window.RepositoryPane.Changes.List, "New");

        void Check(Control view, params string[] expected)
        {
            Dispatcher.UIThread.RunJobs();
            var texts = view.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible && t.Text?.Length > 0 && t.FindAncestorOfType<ScrollViewer>() is not null && t.FindAncestorOfType<TextBox>() is null).ToList();
            Assert.All(expected, e => Assert.Contains(texts, t => t.Text!.Contains(e)));
            Assert.All(texts, t =>
            {
                var scroll = t.FindAncestorOfType<ScrollViewer>()!;
                Assert.InRange(t.TranslatePoint(new(t.Bounds.Width, 0), scroll)!.Value.X, 0, scroll.Bounds.Width - 16);
            });
        }
    }

    // Beside a repository

    [AvaloniaFact]
    public async Task Views_of_a_repository_with_a_solution()
    {
        Git.Init();
        WriteSolution(Git.Repo);
        Git.Commit("a");
        var window = await OpenRepo();
        await Read(window);
        await Until(window, s => s.History is not null, "the history");
        var pane = window.Pane;
        Assert.True(pane.SolutionButton.IsVisible && pane.HistoryButton.IsChecked == true && window.RepositoryPane.IsVisible && !PaneOf(window).IsVisible);
        Click(pane.SolutionButton);
        Assert.True(Settings.Current.PrefersSolution);
        Assert.True(PaneOf(window).IsEffectivelyVisible && !window.RepositoryPane.IsVisible);
        Assert.Equal((true, false, false), (pane.SolutionButton.IsChecked, pane.HistoryButton.IsChecked, pane.ChangesButton.IsChecked));

        // A repository without a solution does not change what the user prefers.
        var other = Git.Folder("other");
        Git.Init(other).Commit("b", repo: other);
        window.Tabs.Active!.Navigate(At(other));
        await WaitFor(() => window.RepositoryPane.IsEffectivelyVisible && !pane.SolutionButton.IsVisible, "the history of the other one");
        Assert.True(pane.HistoryButton.IsChecked);
        Assert.True(Settings.Current.PrefersSolution);
        await Until(window, s => s.History is not null, "its history");
        window.Tabs.Active.GoBack();
        await WaitFor(() => PaneOf(window).IsEffectivelyVisible, "the solution again");

        // Nobody can click the button before git has answered.
        await WaitFor(() => pane.ChangesButton.IsEffectivelyVisible, "the button for the changes");
        Click(pane.ChangesButton);
        Assert.False(Settings.Current.PrefersSolution);
        await WaitFor(() => window.RepositoryPane.Changes.IsEffectivelyVisible, "the changes");

        // The segment of the status bar leads to the changes from every view.
        Click(pane.SolutionButton);
        window.ShowChanges();
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.RepositoryPane.Changes.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task Solution_does_not_read_the_history()
    {
        Git.Init();
        WriteSolution(Git.Repo);
        Git.Commit("a");
        Settings.Update(s => s with { PrefersSolution = true });
        var views = new List<string>();
        var window = Shell.Services.Windows.Open(At(Git.Repo));
        window.Pane.ViewChanged += () => views.Add(PaneOf(window).IsVisible ? "solution" : window.RepositoryPane.IsVisible ? "repository" : "none");
        await Until(window, s => s.Changes is not null, "the changes");
        await Read(window);
        Assert.Null(window.Repository.State!.History);
        Assert.DoesNotContain("repository", views);
        Assert.Equal("Changes (0)", window.Pane.ChangesButton.Content);
    }

    [AvaloniaFact]
    public async Task Refused_repository_with_a_solution()
    {
        Git.Init();
        WriteSolution(Git.Repo);
        Git.Commit("a");
        File.AppendAllText(Path.Combine(Git.Repo, ".git", "config"), "\n[broken");
        var window = await OpenRepo();
        await Read(window);
        await WaitFor(() => window.RepositoryPane.Message?.StartsWith("Git does not open", StringComparison.Ordinal) == true, "the message");
        Assert.True(window.RepositoryPane.IsEffectivelyVisible);
        Click(window.Pane.SolutionButton);
        Assert.Equal(Start, Rows(window));
        Assert.True(PaneOf(window).IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task View_used_last_counts_in_every_window_and_after_a_restart()
    {
        Git.Init();
        WriteSolution(Git.Repo);
        Git.Commit("a");
        var first = await OpenRepo();
        var second = await OpenRepo();
        await Read(first);
        await Read(second);
        Click(first.Pane.SolutionButton);
        Assert.True(PaneOf(second).IsEffectivelyVisible);
        Shell.Restart();
        var third = await OpenRepo();
        await Read(third);
        Assert.True(PaneOf(third).IsEffectivelyVisible);
        Click(third.Pane.HistoryButton);
        Assert.False(PaneOf(third).IsVisible);
    }

    [AvaloniaFact]
    public async Task Repository_without_git()
    {
        Git.Init();
        WriteSolution(Git.Repo);
        Git.Environment["PATH"] = "";
        var window = await OpenSolution(Git.Repo);
        await WaitFor(() => window.Repository.IsKnown, "that there is no git");
        Assert.Equal((true, false, false), (window.Pane.SolutionButton.IsVisible, window.Pane.HistoryButton.IsVisible, window.Pane.ChangesButton.IsVisible));
        Assert.True(PaneOf(window).IsEffectivelyVisible);
        Assert.False(Settings.Current.PrefersSolution);
    }

    [AvaloniaTheory]
    [InlineData(true, 300, 2900)]
    [InlineData(false, 3000, 30_000)]
    public async Task Slow_git(bool prefersSolution, int wait, int limit)
    {
        Git.Init();
        WriteSolution(Git.Repo);
        Git.Commit("a");
        Settings.Update(s => s with { PrefersSolution = prefersSolution });
        var window = await OpenRepo();

        // What git says is held back.
        var held = new List<Action>();
        var git = Shell.Services.Provider.GetRequiredService<GitFeature>();
        using var repository = new RepositoryModel(git.Repositories, Settings, held.Add);
        using var solutions = new SolutionModel(Shell.Services.Provider.GetRequiredService<SolutionFeature>().Threads, a => Dispatcher.UIThread.Post(a));
        var pane = new FolderPane(solutions, repository, new RepositoryPane(repository, window.Git, Settings, git.Portraits), Settings);
        repository.Changed += () => pane.Update(true);
        pane.ViewChanged += () => pane.Update(true);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        repository.Follow(window.Tabs.Active);
        solutions.Follow(window.Tabs.Active);
        pane.Update(true);
        await WaitFor(() => solutions.State?.Solution is not null && repository.IsFound, "the solution");
        Assert.False(pane.IsVisible);
        await WaitFor(() => pane.IsVisible, "a view");
        Assert.InRange(watch.ElapsedMilliseconds, wait - 50, limit);
        Assert.True(pane.Solution.IsVisible && pane.SolutionButton.IsVisible && !pane.HistoryButton.IsVisible);

        // Only the buttons are added later.
        await WaitFor(() => held.Count > 0, "an answer");
        foreach (var action in held.ToList())
            action();
        Assert.True(pane.HistoryButton.IsVisible && pane.Solution.IsVisible);
        Click(pane.HistoryButton);
        Assert.False(pane.Solution.IsVisible);
    }

    // Keyboard and screen readers

    [AvaloniaFact]
    public async Task Keyboard()
    {
        WriteSolution(Root);
        var window = await OpenSolution(Root);
        var tree = PaneOf(window).Tree;

        // The focus counts, even if nothing is selected.
        tree.ContainerFromIndex(4)!.Focus();
        tree.SelectedItem = null;
        window.Press(Key.Right);
        Assert.True(RowOf(window, "App").Text.IsExpanded);
        window.Press(Key.Left);
        tree.Select(4);
        string Selected() => ((SolutionRow)tree.SelectedItem!).Text.Title;
        Assert.Equal("App", Selected());
        window.Press(Key.Right);
        Assert.True(RowOf(window, "App").Text.IsExpanded);
        window.Press(Key.Right);
        Assert.Equal("Projects", Selected());
        window.Press(Key.Down);
        Assert.Equal("Core", Selected());
        window.Press(Key.Left);
        Assert.Equal("Projects", Selected());
        window.Press(Key.Enter);
        Assert.False(RowOf(window, "Projects").Text.IsExpanded);
        window.Press(Key.Left);
        Assert.Equal("App", Selected());
        window.Press(Key.Left);
        Assert.Equal(Start, Rows(window));

        // Keys for files do not reach them from here.
        window.Press(Key.Delete);
        Assert.Empty(Shell.Requests);
        window.Press(Key.Enter);
        await Loaded(window.Tabs.Active!, At(Path.Combine(Root, @"src\App")));
        await WaitFor(() => window.Solutions.Current?.Name == "App", "the open project");
        Assert.True(tree.IsKeyboardFocusWithin);
        window.Press(Key.Down);
        Assert.Equal("Broken", Selected());
    }

    [AvaloniaFact]
    public async Task Screen_readers()
    {
        WriteSolution(Root);
        var window = await OpenSolution(Path.Combine(Root, @"src\App"));
        Dispatcher.UIThread.RunJobs();
        var tree = PaneOf(window).Tree;
        AutomationPeer PeerOf(string title)
        {
            tree.ScrollIntoView(RowOf(window, title));
            Dispatcher.UIThread.RunJobs();
            return ControlAutomationPeer.CreatePeerForElement(tree.ContainerFromItem(RowOf(window, title))!);
        }

        Assert.Equal("App, app, net10.0-windows, contains the open folder", PeerOf("App").GetName());
        Assert.Equal("Level 1", PeerOf("App").GetHelpText());
        Assert.Equal("Tests, solution folder, 2 projects", PeerOf("Tests").GetName());
        Assert.Equal("Gone, missing", PeerOf("Gone").GetName());
        Assert.StartsWith("Level 3. ", PeerOf("Gone").GetHelpText());
        var expand = PeerOf("App").GetProvider<IExpandCollapseProvider>()!;
        Assert.Equal(ExpandCollapseState.Collapsed, expand.ExpandCollapseState);
        expand.Expand();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ExpandCollapseState.Expanded, expand.ExpandCollapseState);
        Assert.Equal("Avalonia, 12.2.2", PeerOf("Avalonia").GetName());
        expand.Collapse();
        Assert.Equal(ExpandCollapseState.Collapsed, expand.ExpandCollapseState);
        Assert.Equal(ExpandCollapseState.LeafNode, PeerOf("Empty").GetProvider<IExpandCollapseProvider>()!.ExpandCollapseState);
        Assert.Equal("Used by App.Tests", AutomationProperties.GetName(PaneOf(window).Users.Single()));
    }
}
