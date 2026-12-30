using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fex.App.Settings;
using Fex.App.Windows;
using Fex.App.Updates;
using Fex.Core.Files;
using Fex.Core.Settings;
using static Fex.App.Tests.TestShell;
using Location = Fex.Core.Navigation.Location;

namespace Fex.App.Tests.Settings;

public sealed class SettingsTests : IDisposable
{
    private readonly TestShell _shell = new();

    public void Dispose() => _shell.Dispose();

    private static SettingsPage PageOf(ExplorerWindow window)
    {
        Assert.NotNull(window.SettingsPage);
        window.UpdateLayout();
        return window.SettingsPage;
    }

    private async Task<(ExplorerWindow Window, SettingsPage Page)> OpenPage()
    {
        var window = await _shell.Open();
        window.Press(Key.F12);
        return (window, PageOf(window));
    }

    private static void Toggle(ExplorerWindow window, ToggleSwitch control)
    {
        Assert.True(control.Focus());
        window.Press(Key.Space);
    }

    // The page

    [AvaloniaFact]
    public async Task Opens_and_closes_in_every_way()
    {
        var window = await _shell.Open();
        var other = await _shell.Open();
        window.Activate();
        Action[] closing =
        [
            () => window.Press(Key.F12),
            () => window.Press(Key.Escape),
            () => window.Click(window.CenterOf(PageOf(window).Back)),
        ];
        foreach (var close in closing)
        {
            window.Click(window.CenterOf(window.CommandBar.Settings));
            Assert.True(PageOf(window).Back.IsFocused);
            Assert.False(window.List.IsEffectivelyVisible);
            Assert.Null(other.SettingsPage);
            close();
            Assert.Null(window.SettingsPage);
            Assert.True(window.List is { IsEffectivelyVisible: true, IsFocused: true });
        }
    }

    [AvaloniaFact]
    public async Task Files_are_as_before_after_closing()
    {
        for (var i = 0; i < 200; i++)
            _shell.Temp.File($"file{i:000}.txt");
        var window = await _shell.Open();
        window.Press(Key.F3);
        window.Type("file");
        await WaitFor(() => window.Tabs.Active!.Filter == "file" && window.Tabs.Active.Items.Count == 200, "the filter");

        // F12 also works from a text field.
        window.List.Offset = new Vector(0, 900);
        window.Tabs.Active!.Selection.SelectOnly(40);
        var (offset, selected) = (window.List.Offset, window.Selected());
        window.FilterBox.Focus();
        window.Press(Key.F12);
        PageOf(window);
        await WaitFor(() => true);
        window.Press(Key.F12);
        window.UpdateLayout();

        Assert.Equal("file", window.FilterBox.Text);
        Assert.Equal(200, window.Tabs.Active.Items.Count);
        Assert.Equal(selected, window.Selected());
        Assert.Equal(offset, window.List.Offset);
        Assert.NotEqual(0, offset.Y);
    }

    [AvaloniaFact]
    public async Task Using_tabs_closes_the_page()
    {
        const RawInputModifiers ctrl = RawInputModifiers.Control;
        var window = await _shell.Open();
        window.Tabs.Add(_shell.Services.OpenTab(Location.ThisPc), activate: false);
        window.UpdateLayout();
        Action[] uses =
        [
            () => window.Click(window.CenterOf(window.Strip.Items.First())),
            () => window.Click(window.CenterOf(window.Strip.Items.Last())),
            () => window.Press(Key.Tab, ctrl),
            () => window.Press(Key.D1, ctrl),
            () => window.Press(Key.T, ctrl),
            () => window.Press(Key.W, ctrl),
        ];
        foreach (var use in uses)
        {
            window.Press(Key.F12);
            PageOf(window);
            use();
            Assert.Null(window.SettingsPage);
            Assert.True(window.List.IsEffectivelyVisible);
        }
    }

    [AvaloniaFact]
    public async Task Session_comes_back_without_the_page()
    {
        var window = _shell.Services.Windows.Launch([_shell.Temp.Path]);
        await Loaded(window.Tabs.Active!, _shell.Folder);
        window.Press(Key.F12);
        PageOf(window);
        window.Close();
        _shell.Restart();

        var restored = _shell.Services.Windows.Launch([]);

        await Loaded(restored.Tabs.Active!, _shell.Folder);
        Assert.Null(restored.SettingsPage);
        Assert.True(restored.List.IsEffectivelyVisible);
    }

    // The files behind it

    [AvaloniaFact]
    public async Task No_shortcut_reaches_the_files()
    {
        _shell.Temp.File("a");
        _shell.SetForeignClipboard(new ClipboardFiles([_shell.Temp.File("b")], IsCut: false));
        var window = await _shell.Open();
        window.Click("a");
        var (tab, view, location) = (window.Tabs.Active!, window.Tabs.Active!.View, window.Tabs.Active.Location);
        foreach (var shortcut in Shortcuts.All.Where(s => !ExplorerWindow.WorksInSettings(s.Command)))
        {
            if (window.SettingsPage is null)
                window.Press(Key.F12);
            var page = PageOf(window);

            // Not on a button, which Enter would press.
            page.Extensions.Focus();
            window.Press(shortcut.Key, (RawInputModifiers)(int)shortcut.Modifiers);
            window.Execute(shortcut.Command, shortcut.Argument);
            Assert.Same(page, window.SettingsPage);
        }

        window.Press(Key.Escape);
        Assert.Equal("a", window.Selected());
        Assert.Equal((view, location), (tab.View, tab.Location));
        Assert.False(tab.CanGoBack || tab.Pending is not null || window.List.Editor is not null);
        Assert.False(window.Address.Editor.IsEffectivelyVisible);
        Assert.False(_shell.Services.Settings.Current.ShowPreviewPane);
        Assert.Empty(_shell.Requests);
        Assert.Empty(_shell.Opened);
        Assert.Null(_shell.Properties);
        Assert.False(((IFileClipboard)_shell).IsOwn);
    }

    [Fact]
    public void Only_commands_without_files_work_on_the_page() => Assert.Equal(
        [
            AppCommand.Cancel, AppCommand.NewTab, AppCommand.CloseTab, AppCommand.NewWindow, AppCommand.NextTab,
            AppCommand.PreviousTab, AppCommand.GoToTab, AppCommand.FullScreen, AppCommand.Settings,
        ],
        Enum.GetValues<AppCommand>().Where(ExplorerWindow.WorksInSettings));

    [AvaloniaFact]
    public async Task Extra_mouse_buttons_and_drops_do_nothing()
    {
        var sub = _shell.Temp.Folder("sub");
        var file = _shell.Temp.File("a");
        var window = await _shell.Open();
        window.Tabs.Active!.Navigate(sub);
        await Loaded(window.Tabs.Active, sub);
        window.Press(Key.F12);
        PageOf(window);
        var point = new Point(window.Bounds.Width / 2, window.Bounds.Height / 2);

        window.Click(point, button: MouseButton.XButton1);
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile((await window.StorageProvider.TryGetFileFromPathAsync(file))!));
        foreach (var at in new[] { point, new Point(60, point.Y) })
        {
            foreach (var type in new[] { RawDragEventType.DragEnter, RawDragEventType.DragOver, RawDragEventType.Drop })
                window.DragDrop(at, type, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
        }

        await WaitFor(() => true);
        Assert.Equal(sub, window.Tabs.Active.Location);
        Assert.Null(window.Tabs.Active.Pending);
        Assert.Empty(_shell.Requests);
        Assert.Equal([_shell.Temp.Path], _shell.Services.Settings.Pins.Select(p => p.Path));
        PageOf(window);
    }

    // Options

    [AvaloniaFact]
    public async Task Options_are_the_same_everywhere()
    {
        var (window, page) = await OpenPage();
        var other = await _shell.Open();
        other.Press(Key.F12);
        var otherPage = PageOf(other);
        window.Activate();
        var settings = _shell.Services.Settings;
        (ToggleSwitch Here, ToggleSwitch There, Func<bool> Value)[] options =
        [
            (page.Extensions, otherPage.Extensions, () => settings.Current.ShowExtensions),
            (page.HiddenItems, otherPage.HiddenItems, () => settings.Current.ShowHiddenItems),
            (page.PreviewPane, otherPage.PreviewPane, () => settings.Current.ShowPreviewPane),
            (page.Pictures, otherPage.Pictures, () => settings.Current.ProfilePictures == true),
        ];
        foreach (var (here, there, value) in options)
        {
            var before = value();
            Assert.Equal((before, before), (here.IsChecked, there.IsChecked));
            Toggle(window, here);
            Assert.Equal((!before, !before, !before), (value(), here.IsChecked, there.IsChecked));
        }

        // As the menus do it.
        settings.Update(s => s with { ShowHiddenItems = false, ProfilePictures = false });
        Assert.Equal((false, false), (page.HiddenItems.IsChecked, page.Pictures.IsChecked));
    }

    [AvaloniaFact]
    public async Task Opening_the_page_decides_nothing()
    {
        var (window, page) = await OpenPage();
        Assert.False(page.Pictures.IsChecked);
        Assert.Contains("gravatar.com", ControlAutomationPeer.CreatePeerForElement(page.Pictures).GetHelpText());
        window.Press(Key.Escape);
        Assert.Null(_shell.Services.Settings.Current.ProfilePictures);
    }

    [AvaloniaFact]
    public async Task Hooks_can_be_forbidden_again()
    {
        var settings = _shell.Services.Settings;
        string[] roots = [_shell.Temp.Folder("one").Path, @"C:\no longer there", _shell.Temp.Folder("three").Path];
        foreach (var root in roots)
            settings.ApproveHooks(root, true);
        var (window, page) = await OpenPage();
        Assert.Equal(3, page.RemoveHookButtons.Count());

        var gone = page.RemoveHookButtons.ElementAt(1);
        Assert.Contains(roots[1], ControlAutomationPeer.CreatePeerForElement(gone).GetName());
        gone.Focus();
        window.Press(Key.Enter);
        Assert.False(settings.AreHooksApproved(roots[1]));
        Assert.True(settings.AreHooksApproved(roots[0]) && settings.AreHooksApproved(roots[2]));

        // The keyboard stays in the list, and goes to the start when it is empty.
        Assert.True(page.RemoveHookButtons.ElementAt(1).IsFocused);
        window.Press(Key.Enter);
        window.Press(Key.Enter);
        Assert.Empty(settings.Current.HookRepositories);
        Assert.True(page.Back.IsFocused);
        Assert.Contains(page.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.StartsWith("No repository", StringComparison.Ordinal) == true);
    }

    // Windows+E

    [AvaloniaFact]
    public async Task Windows_e_is_taken_and_returned()
    {
        var (window, page) = await OpenPage();
        Assert.True(page.ExplorerKey is { IsEnabled: true, IsChecked: false });

        Toggle(window, page.ExplorerKey);
        await WaitFor(() => _shell.KeyState.Owner == ExplorerKeyOwner.App, "taken");
        await WaitFor(() => page.ExplorerKey.IsChecked == true);
        Toggle(window, page.ExplorerKey);
        await WaitFor(() => _shell.KeyState.Owner == ExplorerKeyOwner.Windows, "returned");
        Assert.False(page.ExplorerKey.IsChecked);
        Assert.Null(page.ExplorerKeyError);
    }

    [AvaloniaFact]
    public async Task Windows_e_of_another_program_is_named()
    {
        _shell.KeyState = new(ExplorerKeyOwner.Other, "Files.exe");
        var (window, page) = await OpenPage();
        await WaitFor(() => page.ExplorerKeyNote!.Contains("Files.exe", StringComparison.Ordinal), "the name");
        Assert.False(page.ExplorerKey.IsChecked);
        Assert.Equal(ExplorerKeyOwner.Other, _shell.KeyState.Owner);

        Toggle(window, page.ExplorerKey);
        await WaitFor(() => _shell.KeyState.Owner == ExplorerKeyOwner.App, "taken");
        await WaitFor(() => !page.ExplorerKeyNote!.Contains("Files.exe", StringComparison.Ordinal), "the note");
    }

    [AvaloniaFact]
    public async Task Failed_change_shows_the_reason_and_the_real_state()
    {
        _shell.KeyError = "Access is denied.";
        var (window, page) = await OpenPage();
        Toggle(window, page.ExplorerKey);
        await WaitFor(() => page.ExplorerKeyError is not null, "the error");
        Assert.Contains("Access is denied.", page.ExplorerKeyError);
        Assert.False(page.ExplorerKey.IsChecked);

        _shell.KeyError = null;
        Toggle(window, page.ExplorerKey);
        await WaitFor(() => page.ExplorerKeyError is null && page.ExplorerKey.IsChecked == true, "success");
    }

    [AvaloniaFact]
    public async Task Change_made_elsewhere_is_shown_on_return()
    {
        _shell.KeyState = new(ExplorerKeyOwner.App);
        var (window, page) = await OpenPage();
        await WaitFor(() => page.ExplorerKey.IsChecked == true, "the state");

        var other = new Window();
        other.Show();
        other.Activate();
        Dispatcher.UIThread.RunJobs();
        _shell.KeyState = new(ExplorerKeyOwner.Other, "Files.exe");
        window.Activate();
        await WaitFor(() => page.ExplorerKey.IsChecked == false, "the change");
        other.Close();
    }

    [AvaloniaFact]
    public async Task Windows_e_needs_an_installed_copy()
    {
        _shell.IsInstalled = false;
        _shell.Restart();
        var (_, page) = await OpenPage();
        Assert.True(page.ExplorerKey is { IsVisible: true, IsEnabled: false, IsChecked: false });
        Assert.Contains("installed", page.ExplorerKeyNote);
    }

    // Everyone can use it

    [AvaloniaFact]
    public async Task Keyboard_and_screen_reader_reach_every_option_in_the_smallest_window()
    {
        var root = @"C:\a folder with a rather long name\and another one in it\repository";
        _shell.Services.Settings.ApproveHooks(root, true);
        var window = await _shell.Open();
        (window.Width, window.Height) = (window.MinWidth, window.MinHeight);
        window.Press(Key.F12);
        var page = PageOf(window);
        await WaitFor(() => true);
        Assert.Equal(AppVersion.Text, page.Version.Text);
        Assert.True(new Rect(window.ClientSize).Contains(new Rect(page.Version.TranslatePoint(default, window)!.Value, page.Version.Bounds.Size)));

        Control[] expected = [page.ExplorerKey, page.JumpList, page.Extensions, page.HiddenItems, page.PreviewPane,
            page.Powerline, .. page.PowerlineOptions, page.Pictures, page.RemoveHookButtons.Single()];
        foreach (var control in expected)
        {
            window.Press(Key.Tab);
            window.UpdateLayout();
            Assert.Same(control, window.FocusManager!.GetFocusedElement());

            // It was scrolled into view.
            var area = new Rect(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);
            Assert.True(new Rect(window.ClientSize).Contains(area), $"{control} at {area}");
            Assert.NotEmpty(ControlAutomationPeer.CreatePeerForElement(control).GetName());
        }

        // Further on it goes through the tabs, but never to what is hidden.
        for (var i = 0; i < 12; i++)
        {
            window.Press(Key.Tab);
            Assert.True(((Visual)window.FocusManager!.GetFocusedElement()!).IsEffectivelyVisible);
        }

        Assert.All(
            page.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible),
            t => Assert.True(t.DesiredSize.Width <= t.Bounds.Width + t.Margin.Left + t.Margin.Right + 1, $"'{t.Text}' is cut off"));
    }
}
