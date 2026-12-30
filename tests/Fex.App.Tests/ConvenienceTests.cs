using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fex.App.Panes;
using Fex.App.Windows;
using Fex.Core.Folders;
using Fex.Core.Locations;
using static Fex.App.Tests.TestShell;
using Location = Fex.Core.Locations.Location;

namespace Fex.App.Tests;

/// <summary>Default folders and own pins in Quick access.</summary>
public sealed class QuickAccessTests : IDisposable
{
    private readonly TestShell _shell = new();
    private readonly FolderLocation _profile, _downloads, _screenshots, _own;

    public QuickAccessTests()
    {
        // As if the user had moved them away from their usual places.
        (_profile, _downloads) = (_shell.Temp.Folder("Sam"), _shell.Temp.Folder("Downloads"));
        (_screenshots, _own) = (_shell.Temp.Folder("Moved shots"), _shell.Temp.Folder("Own"));
        _shell.Defaults = new DefaultPins(_profile.Path, _downloads.Path, null, _screenshots.Path);
        _shell.Restart();
        var settings = _shell.Services.Settings;
        settings.Unpin(settings.Pins);
        settings.Pin([_profile, _downloads, _screenshots, _own]);
    }

    public void Dispose() => _shell.Dispose();

    private static NavigationNode? Node(ExplorerWindow window, Location location) =>
        window.Navigation.Nodes.FirstOrDefault(n => n.Parent?.Location == Location.QuickAccess && n.Location.Equals(location));

    private static async Task<Control> Row(ExplorerWindow window, Location location)
    {
        await WaitFor(() => Node(window, location) is { } n && window.Navigation.ContainerFromItem(n) is { Bounds.Width: > 0 }, "row");
        window.UpdateLayout();
        return window.Navigation.ContainerFromItem(Node(window, location)!)!;
    }

    private static TextBlock? PinOf(Control row) =>
        row.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(t => t.Text == "\uE840");

    [AvaloniaFact]
    public async Task Only_the_profile_and_screenshots_have_symbols_and_only_in_quick_access()
    {
        var window = await _shell.Open(Location.QuickAccess);
        FolderSymbol[] expected = [FolderSymbol.Person, FolderSymbol.None, FolderSymbol.Picture, FolderSymbol.None];
        await WaitFor(() => Node(window, _own) is not null, "pins");

        Assert.Equal(expected, window.Navigation.Nodes.Skip(1).Take(4).Select(n => n.Icon.Symbol));
        var page = window.Tabs.Active!.Items.ToDictionary(i => i.Path, i => i.Symbol);
        Assert.Equal(expected, new[] { _profile, _downloads, _screenshots, _own }.Select(f => page[f.Path]));

        // The list of the parent folder, and the tree, which reads its folders the same way.
        var list = await _shell.Open(_shell.Folder);
        Assert.All(list.Tabs.Active!.Items, i => Assert.Equal(FolderSymbol.None, i.Symbol));
        Assert.All(await _shell.Services.ReadSubfolders(_shell.Folder), i => Assert.Equal(FolderSymbol.None, i.Symbol));
        Assert.Equal(FolderSymbol.None, AddressBar.IconItem(_profile).Symbol);
    }

    [AvaloniaFact]
    public async Task Only_folders_pinned_by_the_user_show_a_pin()
    {
        var window = await _shell.Open();
        var row = await Row(window, _own);
        Assert.NotNull(PinOf(row));
        Assert.Equal("Pinned", AutomationProperties.GetHelpText(row));
        Assert.Equal("Own", ControlAutomationPeer.CreatePeerForElement(row).GetName());
        Assert.Equal("Pinned", ControlAutomationPeer.CreatePeerForElement(row).GetHelpText());

        foreach (var location in new[] { _profile, _downloads, _screenshots })
        {
            Assert.Null(PinOf(await Row(window, location)));
            Assert.NotEqual("Pinned", AutomationProperties.GetHelpText(await Row(window, location)));
        }

        // A default folder stays one after it was unpinned and pinned again.
        window.TogglePin(_downloads);
        await WaitFor(() => Node(window, _downloads) is null, "unpinned");
        window.TogglePin(_downloads);
        Assert.Null(PinOf(await Row(window, _downloads)));
        Assert.NotNull(PinOf(await Row(window, _own)));
        Assert.DoesNotContain(window.Navigation.Nodes, n => n.IsPinnedByUser && n.Parent?.Location != Location.QuickAccess);
    }

    [AvaloniaFact]
    public async Task Pin_stays_visible_next_to_a_long_name_and_can_be_clicked()
    {
        var folder = _shell.Temp.Folder("A name that is much too long for a pane that is as narrow as this one is here");
        _shell.Services.Settings.Pin([folder]);
        _shell.Services.Settings.Update(s => s with { NavigationPaneWidth = 160 });
        var window = await _shell.Open();
        foreach (var location in new[] { folder, _own })
        {
            var row = await Row(window, location);
            var pin = PinOf(row)!;
            var right = pin.TranslatePoint(new Point(pin.Bounds.Width, 0), window.Navigation)!.Value.X;
            Assert.InRange(right, window.Navigation.Bounds.Width - 30, window.Navigation.Bounds.Width);
            Assert.True(pin.Bounds.Width > 5);
        }

        window.Click(window.CenterOf(PinOf(await Row(window, folder))!));
        await Loaded(window.Tabs.Active!, folder);
    }
}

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
