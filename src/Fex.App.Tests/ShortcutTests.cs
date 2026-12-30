using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Fex.App.Windows;
using Fex.Core.Settings;
using static Fex.App.Tests.TestShell;
using Location = Fex.Core.Locations.Location;

namespace Fex.App.Tests;

public sealed class ShortcutTests : IDisposable
{
    private const KeyModifiers None = KeyModifiers.None, Ctrl = KeyModifiers.Control, Shift = KeyModifiers.Shift,
        Alt = KeyModifiers.Alt, CtrlShift = Ctrl | Shift;

    private readonly TestShell _shell = new();

    public void Dispose() => _shell.Dispose();

    /// <summary>Every shortcut of the keyboard-shortcuts spec. Ctrl and the mouse wheel is tested with the file list.</summary>
    public static TheoryData<Key, KeyModifiers, AppCommand, int> Specified => new()
    {
        { Key.F2, None, AppCommand.Rename, 0 },
        { Key.N, CtrlShift, AppCommand.NewFolder, 0 },
        { Key.C, Ctrl, AppCommand.Copy, 0 },
        { Key.X, Ctrl, AppCommand.Cut, 0 },
        { Key.V, Ctrl, AppCommand.Paste, 0 },
        { Key.Z, Ctrl, AppCommand.Undo, 0 },
        { Key.Delete, None, AppCommand.Delete, 0 },
        { Key.Delete, Shift, AppCommand.DeletePermanently, 0 },
        { Key.C, CtrlShift, AppCommand.CopyAsPath, 0 },
        { Key.Enter, Alt, AppCommand.Properties, 0 },
        { Key.Left, Alt, AppCommand.Back, 0 },
        { Key.Back, None, AppCommand.Back, 0 },
        { Key.Right, Alt, AppCommand.Forward, 0 },
        { Key.Up, Alt, AppCommand.Up, 0 },
        { Key.Enter, None, AppCommand.Open, 0 },
        { Key.F5, None, AppCommand.Refresh, 0 },
        { Key.D, Alt, AppCommand.EditAddress, 0 },
        { Key.L, Ctrl, AppCommand.EditAddress, 0 },
        { Key.F, Ctrl, AppCommand.Filter, 0 },
        { Key.E, Ctrl, AppCommand.Filter, 0 },
        { Key.F3, None, AppCommand.Filter, 0 },
        { Key.T, Ctrl, AppCommand.NewTab, 0 },
        { Key.W, Ctrl, AppCommand.CloseTab, 0 },
        { Key.N, Ctrl, AppCommand.NewWindow, 0 },
        { Key.Tab, Ctrl, AppCommand.NextTab, 0 },
        { Key.Tab, CtrlShift, AppCommand.PreviousTab, 0 },
        { Key.D1, Ctrl, AppCommand.GoToTab, 1 },
        { Key.D2, Ctrl, AppCommand.GoToTab, 2 },
        { Key.D3, Ctrl, AppCommand.GoToTab, 3 },
        { Key.D4, Ctrl, AppCommand.GoToTab, 4 },
        { Key.D5, Ctrl, AppCommand.GoToTab, 5 },
        { Key.D6, Ctrl, AppCommand.GoToTab, 6 },
        { Key.D7, Ctrl, AppCommand.GoToTab, 7 },
        { Key.D8, Ctrl, AppCommand.GoToTab, 8 },
        { Key.D9, Ctrl, AppCommand.GoToTab, 9 },
        { Key.A, Ctrl, AppCommand.SelectAll, 0 },
        { Key.D1, CtrlShift, AppCommand.SetView, (int)FolderViewMode.ExtraLargeIcons },
        { Key.D2, CtrlShift, AppCommand.SetView, (int)FolderViewMode.LargeIcons },
        { Key.D3, CtrlShift, AppCommand.SetView, (int)FolderViewMode.MediumIcons },
        { Key.D4, CtrlShift, AppCommand.SetView, (int)FolderViewMode.SmallIcons },
        { Key.D5, CtrlShift, AppCommand.SetView, (int)FolderViewMode.List },
        { Key.D6, CtrlShift, AppCommand.SetView, (int)FolderViewMode.Details },
        { Key.D7, CtrlShift, AppCommand.SetView, (int)FolderViewMode.Tiles },
        { Key.D8, CtrlShift, AppCommand.SetView, (int)FolderViewMode.Tiles },
        { Key.P, Alt, AppCommand.TogglePreview, 0 },
        { Key.F11, None, AppCommand.FullScreen, 0 },
        { Key.F12, None, AppCommand.Settings, 0 },
        { Key.Escape, None, AppCommand.Cancel, 0 },
    };

    [Theory]
    [MemberData(nameof(Specified))]
    public void Shortcut_leads_to_its_command(Key key, KeyModifiers modifiers, AppCommand command, int argument)
    {
        var shortcut = Shortcuts.Find(key, modifiers, inTextField: false);

        Assert.NotNull(shortcut);
        Assert.Equal((command, argument), (shortcut.Command, shortcut.Argument));
    }

    [Fact]
    public void There_are_no_other_shortcuts() => Assert.Equal(Specified.Count, Shortcuts.All.Count);

    [AvaloniaFact]
    public async Task Window_and_tab_shortcuts()
    {
        const RawInputModifiers ctrl = RawInputModifiers.Control;
        var window = await _shell.Open();
        for (var i = 0; i < 11; i++)
            window.Tabs.Add(_shell.Services.OpenTab(_shell.Folder), activate: false);

        window.Press(Key.D9, ctrl);
        Assert.Same(window.Tabs.All[11], window.Tabs.Active);
        window.Press(Key.D2, ctrl);
        Assert.Same(window.Tabs.All[1], window.Tabs.Active);
        window.Press(Key.Tab, ctrl | RawInputModifiers.Shift);
        Assert.Same(window.Tabs.All[0], window.Tabs.Active);

        window.Press(Key.F11);
        Assert.Equal(WindowState.FullScreen, window.WindowState);
        window.Press(Key.F11);
        Assert.Equal(WindowState.Normal, window.WindowState);

        window.Press(Key.D6, ctrl | RawInputModifiers.Shift);
        Assert.Equal(FolderViewMode.Details, window.Tabs.Active!.View.Mode);

        // Last, because the new window takes the keyboard.
        window.Press(Key.N, ctrl);
        var other = _shell.Services.Windows.All.Single(w => w != window);
        await Loaded(other.Tabs.Active!, _shell.Folder);
    }

    [AvaloniaFact]
    public async Task Item_shortcuts()
    {
        var file = _shell.Temp.File("a b.txt");
        var folder = _shell.Temp.Folder("folder");
        var window = await _shell.Open();
        window.Click("a b.txt");

        window.Press(Key.Enter, RawInputModifiers.Alt);
        Assert.Equal([file], _shell.Properties);
        window.Press(Key.C, RawInputModifiers.Control | RawInputModifiers.Shift);
        string? copied = null;
        await WaitFor(() => (copied = window.Clipboard!.TryGetTextAsync().Result) is not null, "path on the clipboard");
        Assert.Equal($"\"{file}\"", copied);

        window.Click("folder");
        window.Press(Key.Enter);
        await Loaded(window.Tabs.Active!, folder);
        window.Press(Key.Back);
        await Loaded(window.Tabs.Active!, _shell.Folder);
        Assert.Empty(_shell.Requests);
    }

    [AvaloniaFact]
    public async Task Menus_open_from_the_keyboard()
    {
        var file = _shell.Temp.File("a");
        var window = await _shell.Open();

        window.Press(Key.F10, RawInputModifiers.Shift);
        Assert.Empty(_shell.MenuItems!);
        window.Click("a");
        window.Press(Key.Apps);
        Assert.Equal([file], _shell.MenuItems);
        var expected = window.List.PointToScreen(window.List.BoundsOf(0).Center);
        Assert.Equal(expected.Y, _shell.MenuAt!.Value.Y);

        // The test folder is the only pin.
        window.Navigation.SelectedIndex = 1;
        window.Navigation.ContainerFromIndex(1)!.Focus();
        window.Press(Key.Apps);
        await WaitFor(() => window.GetVisualDescendants().OfType<MenuItem>().Any(m => m.Header is "Unpin from Quick access"), "the menu");
    }

    public enum Field
    {
        Address,
        Filter,
        Name,
    }

    [AvaloniaTheory]
    [InlineData(Field.Address)]
    [InlineData(Field.Filter)]
    [InlineData(Field.Name)]
    public async Task Text_fields_keep_their_keys(Field field)
    {
        const RawInputModifiers ctrl = RawInputModifiers.Control;
        var sub = _shell.Temp.Folder("sub");
        _shell.Temp.File(@"sub\abc");
        var window = await _shell.Open();
        window.Tabs.Active!.Navigate(sub);
        await Loaded(window.Tabs.Active, sub);
        await ShowsItems(window, "abc");
        window.Click("abc");
        window.Press(field switch { Field.Address => Key.L, Field.Filter => Key.F, _ => Key.F2 }, field == Field.Name ? default : ctrl);
        var box = field switch
        {
            Field.Address => window.Address.Editor,
            Field.Filter => window.FilterBox,
            _ => window.List.Editor!,
        };
        Assert.True(box.IsFocused);

        window.Press(Key.A, ctrl);
        window.Type("abcd");
        window.Press(Key.Back);
        Assert.Equal("abc", box.Text);
        window.Press(Key.Home);
        window.Press(Key.Delete);
        Assert.Equal("bc", box.Text);
        window.Press(Key.Z, ctrl);
        Assert.NotEqual("bc", box.Text);
        window.Press(Key.A, ctrl);
        Assert.Equal(box.Text, box.SelectedText);
        window.Press(Key.Escape);

        // Nothing has happened to the file or the tab.
        Assert.True(window.List.IsFocused);
        Assert.Empty(_shell.Requests);
        Assert.Equal(sub, window.Tabs.Active.Location);
        Assert.Null(window.Tabs.Active.Pending);
        await ShowsItems(window, "abc");
    }
}
