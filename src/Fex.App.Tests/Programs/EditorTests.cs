using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Fex.App.Windows;
using Fex.Core.Navigation;
using static Fex.App.Tests.TestShell;
using Location = Fex.Core.Navigation.Location;

namespace Fex.App.Tests.Programs;

/// <summary>The button for VS Code. A stand-in takes its place, so nothing is started.</summary>
public sealed class EditorTests : IDisposable
{
    private static readonly string Program = Path.Combine(Environment.SystemDirectory, "notepad.exe");

    private readonly TestShell _shell = new();

    public void Dispose() => _shell.Dispose();

    private async Task<ExplorerWindow> OpenWithEditor(Location? location = null)
    {
        _shell.EditorProgram = Program;
        var window = await _shell.Open(location);
        await WaitFor(() => window.CommandBar.Editor.IsVisible, "the button");
        window.UpdateLayout();
        return window;
    }

    private static double Left(ExplorerWindow window, Control control) => control.TranslatePoint(default, window)!.Value.X;

    [AvaloniaFact]
    public async Task Opens_the_shown_folder_and_not_the_selected_one()
    {
        _shell.Temp.Folder("sub");
        var window = await OpenWithEditor();
        window.Click("sub");
        Assert.Equal("sub", window.Selected());

        window.Click(window.CenterOf(window.CommandBar.Editor));

        await WaitFor(() => _shell.EditorOpened.Count == 1, "opened");
        Assert.Equal((Program, _shell.Temp.Path), _shell.EditorOpened[0]);
        Assert.Null(window.ErrorText);
        Assert.Equal("Open in VS Code", ControlAutomationPeer.CreatePeerForElement(window.CommandBar.Editor).GetName());
        Assert.Equal("Open in VS Code", ToolTip.GetTip(window.CommandBar.Editor));
    }

    [AvaloniaFact]
    public async Task Disabled_where_no_folder_is_shown()
    {
        var window = await OpenWithEditor(Location.ThisPc);
        Assert.False(window.CommandBar.Editor.IsEnabled);
        window.Tabs.Active!.Navigate(Location.QuickAccess);
        await Loaded(window.Tabs.Active, Location.QuickAccess);
        Assert.True(window.CommandBar.Editor is { IsVisible: true, IsEnabled: false, Opacity: < 1 });
        window.Tabs.Active.Navigate(_shell.Folder);
        await Loaded(window.Tabs.Active, _shell.Folder);
        Assert.True(window.CommandBar.Editor is { IsEnabled: true, Opacity: 1 });
    }

    [AvaloniaFact]
    public async Task Failure_is_shown_with_its_reason()
    {
        _shell.EditorError = "Access is denied.";
        var window = await OpenWithEditor();
        window.Click(window.CenterOf(window.CommandBar.Editor));
        await WaitFor(() => window.ErrorText is not null, "the error");
        Assert.Contains("VS Code. Access is denied.", window.ErrorText);
    }

    [AvaloniaFact]
    public async Task Button_follows_installing_and_removing_in_all_windows()
    {
        var (first, second) = (await _shell.Open(), await _shell.Open());
        await WaitFor(() => _shell.EditorSearches > 0, "a search");
        Assert.False(first.CommandBar.Editor.IsVisible);
        Assert.Equal(0, first.CommandBar.Editor.Bounds.Width);

        _shell.EditorProgram = Program;
        await Return(first, () => first.CommandBar.Editor.IsVisible && second.CommandBar.Editor.IsVisible);
        _shell.EditorProgram = null;
        await Return(second, () => !first.CommandBar.Editor.IsVisible && !second.CommandBar.Editor.IsVisible);
    }

    /// <summary>The user comes back from another program.</summary>
    private static async Task Return(ExplorerWindow window, Func<bool> condition)
    {
        var other = new Window();
        other.Show();
        other.Activate();
        Dispatcher.UIThread.RunJobs();
        window.Activate();
        await WaitFor(condition, "the change");
        other.Close();
    }

    [AvaloniaFact]
    public async Task Start_does_not_wait_for_the_search()
    {
        _shell.EditorProgram = Program;
        using var gate = _shell.EditorGate = new ManualResetEventSlim();
        var window = await _shell.Open();
        await WaitFor(() => _shell.EditorSearches == 1, "the search");
        Assert.True(window.IsVisible);
        Assert.False(window.CommandBar.Editor.IsVisible);

        // One that is still running is not started again.
        _shell.Services.Programs.Start();
        await Task.Delay(50);
        Assert.Equal(1, _shell.EditorSearches);
        gate.Set();
        await WaitFor(() => window.CommandBar.Editor.IsVisible, "the button");
    }

    [AvaloniaFact]
    public async Task Tab_key_reaches_the_button()
    {
        var window = await OpenWithEditor();
        for (var i = 0; i < 60 && !window.CommandBar.Editor.IsFocused; i++)
            window.Press(Key.Tab);
        Assert.True(window.CommandBar.Editor.IsFocused);
        window.Press(Key.Space);
        await WaitFor(() => _shell.EditorOpened.Count == 1, "opened");
    }

    [AvaloniaTheory]
    [InlineData(480)]
    [InlineData(800)]
    [InlineData(1000)]
    public async Task Button_keeps_its_place_next_to_the_git_buttons(double width)
    {
        _shell.Git.Init().Commit("a");
        LocationParser.TryParse(_shell.Git.Repo, out var repository, out _);
        var window = await OpenWithEditor();
        window.Width = width;
        window.UpdateLayout();
        var button = window.CommandBar.Editor;
        var fromRight = window.CommandBar.Bounds.Width - Left(window, button);
        Assert.True(Left(window, button) + button.Bounds.Width <= window.CommandBar.Bounds.Width);

        window.Tabs.Active!.Navigate(repository!);
        await WaitFor(() => window.CommandBar.HasGit, "git");
        window.UpdateLayout();
        Assert.InRange(window.CommandBar.Bounds.Width - Left(window, button), 40, fromRight);
        if (width >= 800)
            Assert.True(Left(window, window.CommandBar.Push) + window.CommandBar.Push.Bounds.Width <= Left(window, button));
    }
}
