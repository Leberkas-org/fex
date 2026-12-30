using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Fex.App.Tests.Updates;
using Fex.App.Windows;
using Fex.Core.Navigation;
using Fex.Core.Programs;
using static Fex.App.Tests.TestShell;
using Location = Fex.Core.Navigation.Location;

namespace Fex.App.Tests.Programs;

/// <summary>The buttons for PowerShell and Claude Code, and running scripts. A stand-in takes their place, so nothing is started.</summary>
public sealed class TerminalTests : IDisposable
{
    private static readonly string Program = Path.Combine(Environment.SystemDirectory, "notepad.exe");
    private static readonly ConsolePrograms All = new("powershell.exe", Program, "py.exe", "bash.exe");

    private readonly TestShell _shell = new() { Programs = All };

    public void Dispose() => _shell.Dispose();

    // Buttons

    private async Task<ExplorerWindow> OpenWithPrograms(Location? location = null)
    {
        var window = await _shell.Open(location);
        await WaitFor(() => _shell.Services.Programs.Console is not null, "the search");
        window.UpdateLayout();
        return window;
    }

    [AvaloniaFact]
    public async Task Buttons_open_the_shown_folder_and_not_the_selected_one()
    {
        _shell.Temp.Folder("sub");
        var window = await OpenWithPrograms();
        window.Click("sub");
        var bar = window.CommandBar;

        window.Click(window.CenterOf(bar.PowerShell));
        window.Click(window.CenterOf(bar.ClaudeCode));

        await WaitFor(() => _shell.Started.Count == 2, "started");
        Assert.Equal([("PowerShell", _shell.Temp.Path), ("Claude Code", _shell.Temp.Path)], _shell.Started);
        Assert.Null(window.ErrorText);
        Assert.Equal("Open in PowerShell", ControlAutomationPeer.CreatePeerForElement(bar.PowerShell).GetName());
        Assert.Equal("Start Claude Code here", ControlAutomationPeer.CreatePeerForElement(bar.ClaudeCode).GetName());

        foreach (var button in new[] { bar.PowerShell, bar.ClaudeCode })
        {
            for (var i = 0; i < 60 && !button.IsFocused; i++)
                window.Press(Key.Tab);
            Assert.True(button.IsFocused);
            window.List.Focus();
        }
    }

    [AvaloniaFact]
    public async Task Buttons_are_disabled_where_no_folder_is_shown()
    {
        var window = await OpenWithPrograms(Location.ThisPc);
        var bar = window.CommandBar;
        Assert.True(bar.PowerShell is { IsVisible: true, IsEnabled: false });
        Assert.True(bar.ClaudeCode is { IsVisible: true, IsEnabled: false });
        window.Tabs.Active!.Navigate(_shell.Folder);
        await Loaded(window.Tabs.Active, _shell.Folder);
        Assert.True(bar.PowerShell.IsEnabled && bar.ClaudeCode.IsEnabled);
    }

    [AvaloniaFact]
    public async Task Failures_are_shown_with_their_reason()
    {
        _shell.TerminalError = "Access is denied.";
        var window = await OpenWithPrograms();
        window.Click(window.CenterOf(window.CommandBar.PowerShell));
        await WaitFor(() => window.ErrorText is not null, "the error");
        Assert.Contains("PowerShell. Access is denied.", window.ErrorText);
        window.Tabs.Active!.ShowError(null);
        window.UpdateLayout();
        window.Click(window.CenterOf(window.CommandBar.ClaudeCode));
        await WaitFor(() => window.ErrorText is not null, "the error");
        Assert.Contains("Claude Code could not be started", window.ErrorText);
    }

    [AvaloniaFact]
    public async Task Claude_code_follows_installing_and_removing()
    {
        _shell.Programs = new("powershell.exe");
        var window = await OpenWithPrograms();
        var button = window.CommandBar.ClaudeCode;
        Assert.False(button.IsVisible);
        Assert.Equal(0, button.Bounds.Width);

        foreach (var program in new[] { Program, @"C:\npm\claude.cmd", null })
        {
            _shell.Programs = new("powershell.exe", program);
            var other = new Window();
            other.Show();
            other.Activate();
            Dispatcher.UIThread.RunJobs();
            window.Activate();
            await WaitFor(() => _shell.Services.Programs.Console!.ClaudeCode == program, "the change");
            Assert.Equal(program is not null, button.IsVisible);
            other.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(480, false)]
    [InlineData(560, false)]
    [InlineData(700, false)]
    [InlineData(800, false)]
    [InlineData(850, true)]
    [InlineData(1000, true)]
    [InlineData(1100, true)]
    [InlineData(1300, true)]
    public async Task All_buttons_fit_into_the_window(double width, bool inRepository)
    {
        var updater = new FakeUpdater { Downloaded = "0.2.0" };
        _shell.Updater = updater;
        _shell.Restart();
        _shell.EditorProgram = Program;
        _shell.Git.Init().Commit("a");
        var window = await OpenWithPrograms(inRepository ? LocationParser.FromPath(_shell.Git.Repo) : null);
        window.Width = width;
        var bar = window.CommandBar;
        await WaitFor(() => bar.HasGit == inRepository && bar.Editor.IsVisible && bar.ClaudeCode.IsVisible, "the buttons");
        Check([bar.ClaudeCode, bar.PowerShell, bar.Editor, bar.Settings]);
        _shell.Services.Updates.Start();
        await WaitFor(() => bar.Restart.IsVisible, "the update");
        Check([bar.Restart, bar.ClaudeCode, bar.PowerShell, bar.Editor, bar.Settings]);

        void Check(Control[] order)
        {
            window.UpdateLayout();
            if (inRepository)
                order = [bar.Push, .. order];
            else
                order = [bar.Commands, .. order];
            var left = 0.0;
            foreach (var control in order)
            {
                var x = control.TranslatePoint(default, window)!.Value.X;
                Assert.True(x >= left, $"{control.Bounds} at {x} overlaps, {left} is taken");
                left = x + control.Bounds.Width;
            }

            Assert.True(left <= width);
            var used = bar.Commands.Children.Where(c => c.IsVisible).Max(c => c.Bounds.Right);
            Assert.True(used <= bar.Commands.Bounds.Width + 0.5, $"{used} of {bar.Commands.Bounds.Width}");
        }
    }

    // Running scripts

    private async Task<ExplorerWindow> OpenPreview(params string[] files)
    {
        foreach (var file in files)
            _shell.Temp.File(file, "echo 1\n");
        _shell.Services.Settings.Update(s => s with { ShowPreviewPane = true });
        return await OpenWithPrograms();
    }

    private static async Task Select(ExplorerWindow window, string file)
    {
        window.Click(file);
        await WaitFor(() => window.Preview.Shown is not null && window.Preview.Message is not (Fex.App.Previews.PreviewPane.Neutral or "Loading preview..."), file);
        window.UpdateLayout();
    }

    private string PathOf(string file) => Path.Combine(_shell.Temp.Path, file);

    [AvaloniaFact]
    public async Task Each_script_names_its_program()
    {
        var window = await OpenPreview("a.ps1", "b.bat", "c.CMD", "d.py", "e.sh", "f.txt", "g.cs");
        foreach (var (file, program) in new[] { ("a.ps1", "PowerShell"), ("b.bat", "Command Prompt"), ("c.CMD", "Command Prompt"), ("d.py", "Python"), ("e.sh", "Git Bash") })
        {
            await Select(window, file);
            Assert.True(window.Preview.CanRun, file);
            Assert.Equal("Run with " + program, ControlAutomationPeer.CreatePeerForElement(window.Preview.Run).GetName());
        }

        foreach (var file in new[] { "f.txt", "g.cs" })
        {
            await Select(window, file);
            Assert.False(window.Preview.CanRun, file);
        }
    }

    [AvaloniaFact]
    public async Task Program_that_is_not_installed_is_not_offered()
    {
        _shell.Programs = new("powershell.exe");
        var window = await OpenPreview("d.py", "e.sh");
        await Select(window, "e.sh");
        Assert.False(window.Preview.CanRun);
        await Select(window, "d.py");
        Assert.False(window.Preview.CanRun);

        // It is installed while the script is shown.
        _shell.Programs = All;
        _shell.Services.Programs.Start();
        await WaitFor(() => window.Preview.CanRun, "the button");
    }

    [AvaloniaFact]
    public async Task Script_without_shown_text_is_not_offered()
    {
        var window = await OpenPreview();
        await File.WriteAllBytesAsync(PathOf("a.ps1"), [0, 1, 2, 0, 255, 0, 0]);
        await WaitFor(() => window.Tabs.Active!.Items.Count == 1, "the file");
        await Select(window, "a.ps1");
        Assert.NotNull(window.Preview.Message);
        Assert.False(window.Preview.CanRun);
    }

    [AvaloniaFact]
    public async Task Runs_what_is_shown_and_never_what_was_shown()
    {
        var window = await OpenPreview("a.ps1", "b.ps1");
        await Select(window, "a.ps1");
        var at = window.CenterOf(window.Preview.Run);

        // The next preview is still loading, so there is nothing to press.
        window.Tabs.Active!.Selection.SelectOnly(1);
        Assert.False(window.Preview.CanRun);
        window.UpdateLayout();
        window.Click(at);
        Assert.Empty(_shell.Started);

        await WaitFor(() => window.Preview.CanRun, "the next script");
        window.UpdateLayout();
        window.Click(at);
        window.Click(at);
        await WaitFor(() => _shell.Started.Count > 0, "started");

        // The second click of a double-click does not start it twice.
        await Task.Delay(100);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([("PowerShell", PathOf("b.ps1"))], _shell.Started);
        Assert.Empty(_shell.Opened);
    }

    [AvaloniaTheory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Space)]
    public async Task Keys_run_it_only_from_the_button(Key key)
    {
        var window = await OpenPreview("a.ps1");
        await Select(window, "a.ps1");
        window.Press(Key.Enter);
        Assert.Equal([PathOf("a.ps1")], _shell.Opened);
        Assert.Empty(_shell.Started);

        Assert.True(window.Preview.Run.Focus());
        window.Press(key);
        await WaitFor(() => _shell.Started.Count == 1, "started");
        Assert.Single(_shell.Opened);
    }

    [AvaloniaFact]
    public async Task Double_click_in_the_list_opens_the_file()
    {
        var window = await OpenPreview("a.ps1");
        await Select(window, "a.ps1");
        window.Click("a.ps1");
        window.Click("a.ps1");
        Assert.NotEmpty(_shell.Opened);
        Assert.Empty(_shell.Started);
    }

    [AvaloniaFact]
    public async Task No_button_without_the_pane()
    {
        var window = await OpenPreview("a.ps1");
        await Select(window, "a.ps1");
        window.Press(Key.P, RawInputModifiers.Alt);
        Assert.False(window.Preview.CanRun);
        Assert.False(window.Preview.Run.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public async Task Failure_to_run_is_shown()
    {
        _shell.TerminalError = "The file no longer exists.";
        var window = await OpenPreview("a.ps1");
        await Select(window, "a.ps1");
        window.Click(window.CenterOf(window.Preview.Run));
        await WaitFor(() => window.ErrorText is not null, "the error");
        Assert.Contains("'a.ps1' could not be run. The file no longer exists.", window.ErrorText);
    }

    public enum Answer
    {
        Default,
        Close,
        Run,
    }

    [AvaloniaTheory]
    [InlineData(Answer.Default, false)]
    [InlineData(Answer.Close, false)]
    [InlineData(Answer.Run, true)]
    public async Task Downloaded_script_needs_an_answer_every_time(Answer answer, bool runs)
    {
        var window = await OpenPreview("a.ps1");
        _shell.Downloaded.Add(PathOf("a.ps1"));
        await Select(window, "a.ps1");
        for (var time = 1; time <= 2; time++)
        {
            await WaitFor(() =>
            {
                if (!window.OwnedWindows.OfType<ChoiceWindow>().Any())
                    window.Click(window.CenterOf(window.Preview.Run));
                return window.OwnedWindows.OfType<ChoiceWindow>().Any();
            }, "the question");
            var question = window.OwnedWindows.OfType<ChoiceWindow>().Single();
            Assert.Contains("a.ps1", AutomationProperties.GetName(question));
            Assert.Contains("downloaded", AutomationProperties.GetHelpText(question));
            Assert.Equal(time - 1, runs ? _shell.Started.Count : time - 1);
            if (answer == Answer.Run)
                question.Click(question.CenterOf(question.Answers[1]));
            else
                question.KeyPress(answer == Answer.Default ? Key.Enter : Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
            await WaitFor(() => !question.IsVisible, "the answer");
            await WaitFor(() => !runs || _shell.Started.Count == time, "started");
        }

        Assert.Equal(runs ? 2 : 0, _shell.Started.Count);
    }
}
