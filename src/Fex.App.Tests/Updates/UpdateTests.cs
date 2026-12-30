using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fex.App.Startup;
using Fex.App.Updates;
using Fex.Core.Files;
using Fex.Core.Git;
using Fex.Core.Navigation;
using Velopack.Locators;
using static Fex.App.Tests.TestShell;

namespace Fex.App.Tests.Updates;

/// <summary>Takes the place of Velopack, so nothing is downloaded or installed.</summary>
public sealed class FakeUpdater : IUpdater
{
    public string? Downloaded { get; set; }

    /// <summary>What GitHub offers.</summary>
    public Func<Task<string?>> Newer { get; set; } = () => Task.FromResult<string?>(null);

    public int Searches;

    /// <summary>For each installation, whether the app starts again.</summary>
    public List<bool> Installed { get; } = [];

    public string? FindDownloaded() => Downloaded;

    public Task<string?> Download(CancellationToken cancellation)
    {
        Interlocked.Increment(ref Searches);
        return Newer();
    }

    public void InstallAfterExit(bool restart) => Installed.Add(restart);
}

public abstract class UpdateTestBase : IDisposable
{
    protected UpdateTestBase()
    {
        Shell.Updater = Updater;
        Shell.Restart();
    }

    protected TestShell Shell { get; } = new();

    protected FakeUpdater Updater { get; } = new();

    protected AppUpdates Updates => Shell.Services.Updates;

    public void Dispose() => Shell.Dispose();

    protected async Task MakeReady(string version = "0.2.0")
    {
        Updater.Downloaded = version;
        Updates.Start();
        await WaitFor(() => Updates.Version == version, "the update");
    }

    protected void CloseAll()
    {
        foreach (var window in Shell.Services.Windows.All.ToList())
            window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>A file operation that goes on until the result is completed.</summary>
    protected (TaskCompletionSource End, Task Operation) StartOperation(string name)
    {
        var end = new TaskCompletionSource();
        Shell.OperationDelay = end.Task;
        var request = new FileOperationRequest([new FileStep(FileStepKind.CreateFolder, Shell.Temp.Path, Name: name)]);
        return (end, Shell.Services.Operations.Run(request));
    }
}

/// <summary>Finding and downloading.</summary>
public sealed class UpdateSearchTests : UpdateTestBase
{
    /// <summary>The clock jumps over the ten seconds that are left for the first look, during which nothing else is searched.</summary>
    private Task Start()
    {
        Updates.Start();
        return Updates.FirstLook;
    }

    [AvaloniaFact]
    public async Task Searches_shortly_after_the_start_and_then_regularly()
    {
        await Start();
        Shell.Clock.Advance(AppUpdates.FirstSearch - TimeSpan.FromMilliseconds(1));
        Assert.Equal(0, Updater.Searches);
        Shell.Clock.Advance(TimeSpan.FromMilliseconds(1));
        await WaitFor(() => Updater.Searches == 1, "the first search");
        Assert.Null(Updates.Version);

        Updater.Newer = () => Task.FromResult<string?>("0.2.0");
        await SearchAgain(2);
        await WaitFor(() => Updates.Version == "0.2.0", "the update");

        // One that is released before the first one was installed takes its place.
        Updater.Newer = () => Task.FromResult<string?>("0.3.0");
        await SearchAgain(3);
        await WaitFor(() => Updates.Version == "0.3.0", "the next update");
    }

    private async Task SearchAgain(int count)
    {
        Shell.Clock.Advance(AppUpdates.SearchInterval);
        await WaitFor(() => Updater.Searches == count, "another search");
    }

    [AvaloniaFact]
    public async Task Failed_search_or_download_is_silent_and_repeated()
    {
        var window = await Shell.Open();
        await Start();

        // It may fail before or after it has begun to wait.
        Updater.Newer = () => throw new HttpRequestException("offline");
        Shell.Clock.Advance(AppUpdates.FirstSearch);
        await WaitFor(() => Updater.Searches == 1, "a search");
        Updater.Newer = async () =>
        {
            await Task.Yield();
            throw new IOException("interrupted");
        };
        await SearchAgain(2);
        await Task.Delay(50);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(Updates.Version);
        Assert.Null(window.ErrorText);
        Assert.False(window.CommandBar.Restart.IsVisible);

        Updater.Newer = () => Task.FromResult<string?>("0.2.0");
        await SearchAgain(3);
        await WaitFor(() => window.CommandBar.Restart.IsVisible, "the button");
    }

    [AvaloniaFact]
    public async Task Only_one_search_runs_at_a_time()
    {
        var gate = new TaskCompletionSource<string?>();
        Updater.Newer = () => gate.Task;
        await Start();
        Shell.Clock.Advance(AppUpdates.FirstSearch);
        await WaitFor(() => Updater.Searches == 1, "a search");
        Shell.Clock.Advance(AppUpdates.SearchInterval);
        await Task.Delay(50);
        Assert.Equal(1, Updater.Searches);
        gate.SetResult("0.2.0");
        await WaitFor(() => Updates.Version == "0.2.0", "the update");
    }

    [AvaloniaFact]
    public async Task Update_from_an_earlier_run_is_offered_without_a_search()
    {
        await MakeReady();
        Assert.Equal(0, Updater.Searches);
        Assert.Equal(InstallMode.None, Updates.Mode);

        // Starting the app again only opens a window.
        Shell.Services.Windows.Launch([]);
        var second = Shell.Services.Windows.Launch([Shell.Temp.Path]);
        Assert.Equal(2, Shell.Services.Windows.All.Count);
        Assert.True(second.CommandBar.Restart.IsVisible);
        Assert.Equal(InstallMode.None, Updates.Mode);
        Assert.Empty(Updater.Installed);
    }

    [AvaloniaFact]
    public async Task Without_an_updater_nothing_happens()
    {
        Shell.Updater = null;
        Shell.Restart();
        Updates.Start();
        Shell.Clock.Advance(AppUpdates.SearchInterval);
        var window = await Shell.Open();
        Assert.False(window.CommandBar.Restart.IsVisible);
        window.Close();
        Updates.InstallAfterExit();
        Assert.Equal(InstallMode.None, Updates.Mode);
    }

    [AvaloniaFact]
    public void Only_installed_copies_with_the_normal_profile_are_updated()
    {
        var installed = new TestVelopackLocator("fex", "0.1.0", Shell.Temp.Folder("packages").Path);
        Assert.NotNull(VelopackUpdater.For(new AppProfile(null), installed));
        Assert.Null(VelopackUpdater.For(new AppProfile("test"), installed));

        // These tests run from a build folder.
        Assert.Null(VelopackUpdater.For(new AppProfile(null), VelopackLocator.CreateDefaultForPlatform()));
    }

    [Theory]
    [InlineData(null, "fex", false)]
    [InlineData("", "fex", false)]
    [InlineData("test", "fex-test", true)]
    public void Data_lies_outside_of_the_installation(string? name, string folder, bool isTest)
    {
        var profile = new AppProfile(name);
        Assert.Equal(isTest, profile.IsTest);
        Assert.Equal(folder, profile.Name);
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), folder), profile.DataFolder);
    }
}

/// <summary>Operations that an update must not interrupt.</summary>
public sealed class RunningWorkTests : UpdateTestBase
{
    [AvaloniaFact]
    public async Task Counts_several_operations_and_failed_ones()
    {
        var work = new RunningWork();
        var changes = new List<bool>();
        work.Changed += () => changes.Add(work.IsAny);
        TaskCompletionSource<int> first = new(), second = new();
        var (one, two) = (work.Track(() => first.Task), work.Track(() => second.Task));
        Assert.True(work.IsAny);
        first.SetException(new IOException("failed"));
        await Assert.ThrowsAsync<IOException>(() => one);
        Assert.True(work.IsAny);
        second.SetResult(1);
        Assert.Equal(1, await two);
        Assert.False(work.IsAny);
        await Assert.ThrowsAsync<IOException>(() => work.Track<int>(() => throw new IOException("failed at once")));
        Assert.False(work.IsAny);
        Assert.Equal([true, false, true, false], changes);
    }

    private async Task<List<bool>> ChangesDuring(Func<Task> run)
    {
        var (work, changes) = (Shell.Services.Work, new List<bool>());
        void Add() => changes.Add(work.IsAny);
        work.Changed += Add;
        await run();
        work.Changed -= Add;
        return changes;
    }

    [AvaloniaFact]
    public async Task File_operations_and_undo_count()
    {
        var folder = Path.Combine(Shell.Temp.Path, "new");
        var (end, operation) = StartOperation("new");
        Assert.True(Shell.Services.Work.IsAny);
        end.SetResult();
        await operation;
        Assert.False(Shell.Services.Work.IsAny);
        Assert.True(Directory.Exists(folder));

        Assert.Equal([true, false], await ChangesDuring(() => Shell.Services.Operations.Undo()));
        Assert.False(Directory.Exists(folder));
    }

    [AvaloniaFact]
    public async Task Git_commands_and_clones_count()
    {
        Shell.Git.Init().Commit("a");
        var window = await Shell.Open(LocationParser.FromPath(Shell.Git.Repo));
        await WaitFor(() => window.Git.CanSwitch, "a repository");
        Assert.False(Shell.Services.Work.IsAny);
        Shell.Git.Git(Shell.Git.Repo, "branch", "other");
        Assert.Equal([true, false], await ChangesDuring(() => window.Git.Switch("other")));

        // Nothing answers there.
        Assert.True(GitAddress.TryParse("https://127.0.0.1:1/nobody/nothing.git", out var address));
        GitResult? result = null;
        Assert.Equal([true, false], await ChangesDuring(
            async () => result = await Shell.Services.Clones.Run(address, (FolderLocation)Shell.Folder)));
        Assert.IsType<GitResult.Failed>(result);
    }
}

public sealed class RestartButtonTests : UpdateTestBase
{
    private static bool HasText(Button button) =>
        button.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Restart to update" && t.IsEffectivelyVisible);

    [AvaloniaFact]
    public async Task Appears_in_all_windows_when_an_update_is_ready()
    {
        var (first, second) = (await Shell.Open(), await Shell.Open());
        Assert.False(first.CommandBar.Restart.IsVisible);
        Assert.Equal(0, first.CommandBar.Restart.Bounds.Width);

        await MakeReady();
        var third = await Shell.Open();
        foreach (var window in new[] { first, second, third })
        {
            var button = window.CommandBar.Restart;
            Assert.True(button is { IsVisible: true, IsEnabled: true });
            Assert.Equal("Restart fex to install version 0.2.0", ToolTip.GetTip(button));
            var peer = ControlAutomationPeer.CreatePeerForElement(button);
            Assert.Equal("Restart to update", peer.GetName());
            Assert.Equal("Restart fex to install version 0.2.0", peer.GetHelpText());
        }
    }

    [AvaloniaFact]
    public async Task Disabled_while_an_operation_is_running()
    {
        var window = await Shell.Open();
        await MakeReady();
        var (end, operation) = StartOperation("new");
        var button = window.CommandBar.Restart;
        Assert.True(button is { IsVisible: true, IsEnabled: false });
        Assert.True(ToolTip.GetShowOnDisabled(button));
        Assert.Equal("Version 0.2.0 can be installed when the running file or git operation has ended", ToolTip.GetTip(button));
        Updates.Restart();
        Assert.Equal(InstallMode.None, Updates.Mode);

        end.SetResult();
        await operation;
        await WaitFor(() => button.IsEnabled, "the end");
        Assert.Equal("Restart fex to install version 0.2.0", ToolTip.GetTip(button));
    }

    [AvaloniaFact]
    public async Task Tab_key_reaches_it()
    {
        var restarts = 0;
        Updates.Restarting += () => restarts++;
        var window = await Shell.Open();
        await MakeReady();
        window.UpdateLayout();
        for (var i = 0; i < 60 && !window.CommandBar.Restart.IsFocused; i++)
            window.Press(Key.Tab);
        Assert.True(window.CommandBar.Restart.IsFocused);
        window.Press(Key.Space);
        Assert.Equal(1, restarts);
    }

    [AvaloniaTheory]
    [InlineData(480, false, false)]
    [InlineData(840, false, true)]
    [InlineData(850, true, false)]
    [InlineData(1050, true, false)]
    [InlineData(1260, true, true)]
    public async Task Fits_into_the_window(double width, bool inRepository, bool hasText)
    {
        Shell.EditorProgram = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        Shell.Git.Init().Commit("a");
        var window = await Shell.Open(inRepository ? LocationParser.FromPath(Shell.Git.Repo) : null);
        window.Width = width;
        await MakeReady();
        await WaitFor(() => window.CommandBar.HasGit == inRepository && window.CommandBar.Editor.IsVisible, "the buttons");
        window.UpdateLayout();

        double Left(Control control) => control.TranslatePoint(default, window)!.Value.X;
        double Right(Control control) => Left(control) + control.Bounds.Width;
        var bar = window.CommandBar;
        Assert.Equal(hasText, HasText(bar.Restart));
        Assert.True(Right(bar.Restart) <= Left(bar.Editor));
        if (inRepository)
            Assert.True(Right(bar.Push) <= Left(bar.Restart), $"{Right(bar.Push)} > {Left(bar.Restart)}");
    }
}

/// <summary>Every way the app can end.</summary>
public sealed class InstallTests : UpdateTestBase
{
    [AvaloniaFact]
    public async Task Button_restarts_with_all_windows()
    {
        foreach (var name in new[] { "1", "2", "3" })
            await Shell.Open(Shell.Temp.Folder(name));
        await MakeReady();
        Updates.Restarting += CloseAll;
        var window = Shell.Services.Windows.All[0];
        window.UpdateLayout();
        window.Click(window.CenterOf(window.CommandBar.Restart));

        Assert.Empty(Shell.Services.Windows.All);
        Assert.Equal(InstallMode.InstallAndRestart, Updates.Mode);
        Assert.Empty(Updater.Installed);
        Updates.InstallAfterExit();
        Assert.Equal([true], Updater.Installed);

        Updater.Downloaded = null;
        Shell.Restart();
        Shell.Services.Windows.Launch([]);
        Assert.Equal(["3", "2", "1"], Shell.Services.Windows.All.Select(w => w.Tabs.Active!.Location.DisplayName));
    }

    [AvaloniaFact]
    public async Task Closing_the_last_window_installs_without_a_restart()
    {
        var (first, second) = (await Shell.Open(), await Shell.Open());
        await MakeReady();
        first.Close();
        Assert.Equal(InstallMode.None, Updates.Mode);
        second.Close();
        Assert.Equal(InstallMode.Install, Updates.Mode);
        Updates.InstallAfterExit();
        Assert.Equal([false], Updater.Installed);
    }

    [AvaloniaFact]
    public async Task Closing_during_an_operation_does_not_install()
    {
        await Shell.Open();
        await MakeReady();
        var (end, operation) = StartOperation("new");
        CloseAll();
        Updates.InstallAfterExit();
        Assert.Empty(Updater.Installed);
        end.SetResult();
        await operation;
        Updates.InstallAfterExit();
        Assert.Empty(Updater.Installed);
    }

    [AvaloniaFact]
    public async Task End_of_windows_does_not_install()
    {
        await Shell.Open();
        await MakeReady();
        Updates.OnWindowsEnding();
        CloseAll();
        Updates.InstallAfterExit();
        Assert.Empty(Updater.Installed);
    }

    [AvaloniaFact]
    public async Task Closing_without_an_update_installs_nothing()
    {
        await Shell.Open();
        Updates.Start();
        CloseAll();
        Updates.InstallAfterExit();
        Assert.Empty(Updater.Installed);
    }
}
