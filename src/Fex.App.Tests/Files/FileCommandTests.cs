using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Fex.App.Windows;
using Fex.Core.ContextMenu;
using Fex.Core.Files;
using Fex.Core.Navigation;
using static Fex.App.Tests.TestShell;
using Location = Fex.Core.Navigation.Location;

namespace Fex.App.Tests.Files;

/// <summary>File operations run for real, but <see cref="TestAreaGuard"/> only lets them work on the test's own folder.</summary>
public sealed class FileCommandTests : IDisposable
{
    private const RawInputModifiers Ctrl = RawInputModifiers.Control, Shift = RawInputModifiers.Shift, Alt = RawInputModifiers.Alt;

    private readonly TestShell _shell = new();

    public void Dispose() => _shell.Dispose();

    private string PathOf(string name) => Path.Combine(_shell.Temp.Path, name);

    private async Task<ExplorerWindow> OpenWith(params string[] files)
    {
        foreach (var file in files)
            _shell.Temp.File(file, file);
        return await _shell.Open();
    }

    private static void EnterName(ExplorerWindow window, string name)
    {
        window.List.Editor!.SelectAll();
        window.Type(name);
        window.Press(Key.Enter);
    }

    [AvaloniaFact]
    public async Task Rename_selects_the_name_without_its_extension()
    {
        var window = await OpenWith("report.final.txt");
        window.Click("report.final.txt");

        window.Press(Key.F2);

        Assert.Equal("report.final", window.List.Editor!.SelectedText);
        window.Type("summary");
        window.Press(Key.Enter);
        await ShowsItems(window, "summary.txt");
        await WaitFor(() => window.Selected() == "summary.txt", "new name selected");
        Assert.True(window.List.IsFocused);
    }

    [AvaloniaFact]
    public async Task Escape_keeps_the_old_name_and_text_keys_edit_the_text()
    {
        var window = await OpenWith("abc.txt");
        window.Click("abc.txt");
        window.Press(Key.F2);

        window.Press(Key.Home);
        window.Press(Key.Delete);
        Assert.Equal("bc.txt", window.List.Editor!.Text);
        window.Press(Key.End);
        window.Press(Key.Back);
        Assert.Equal("bc.tx", window.List.Editor.Text);
        window.Press(Key.A, Ctrl);
        Assert.Equal("bc.tx", window.List.Editor.SelectedText);
        window.Press(Key.Escape);

        Assert.False(window.List.IsRenaming);
        Assert.Empty(_shell.Requests);
        Assert.Equal("abc.txt", window.Shown());
        Assert.Equal(_shell.Folder, window.Tabs.Active!.Location);
    }

    [AvaloniaFact]
    public async Task Invalid_name_is_explained()
    {
        var window = await OpenWith("a.txt");
        window.Click("a.txt");
        window.Press(Key.F2);

        EnterName(window, "a?.txt");

        await WaitFor(() => window.ErrorText is not null, "an error");
        Assert.Empty(_shell.Requests);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Changing_the_extension_asks_first(bool confirm)
    {
        var window = await OpenWith("a.txt");
        window.Click("a.txt");
        window.Press(Key.F2);
        EnterName(window, "a.md");

        await WaitFor(() => window.OwnedWindows.Count == 1, "a question");
        Assert.Empty(_shell.Requests);
        var dialog = (MessageWindow)window.OwnedWindows[0];
        await WaitFor(() => dialog.Yes.Bounds.Width > 0);
        dialog.Click(dialog.CenterOf(confirm ? dialog.Yes : dialog.No));
        await WaitFor(() => window.OwnedWindows.Count == 0);

        await ShowsItems(window, confirm ? "a.md" : "a.txt");
        Assert.Equal(confirm ? 1 : 0, _shell.Requests.Count);
    }

    [AvaloniaFact]
    public async Task Renaming_several_numbers_them()
    {
        var window = await OpenWith("x.jpg", "y.png", "z.txt");
        window.Click("x.jpg");
        window.Click("y.png", Shift);
        window.Press(Key.F2);

        EnterName(window, "Trip");

        await ShowsItems(window, "Trip (1).jpg", "Trip (2).png", "z.txt");
    }

    [AvaloniaFact]
    public async Task Renaming_several_leaves_out_taken_names()
    {
        var window = await OpenWith("Trip (2).txt", "x.txt", "y.txt");
        window.Click("x.txt");
        window.Click("y.txt", Shift);
        window.Press(Key.F2);

        EnterName(window, "Trip");

        await ShowsItems(window, "Trip (1).txt", "Trip (2).txt", "Trip (3).txt");
        Assert.Equal("Trip (2).txt", File.ReadAllText(PathOf("Trip (2).txt")));
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Renaming_to_a_taken_name_offers_another(bool accept)
    {
        var window = await OpenWith("a.txt", "b.txt");
        window.Click("a.txt");
        window.Press(Key.F2);
        EnterName(window, "B.txt");

        await WaitFor(() => window.OwnedWindows.Count == 1, "a question");
        Assert.Empty(_shell.Requests);
        var dialog = (MessageWindow)window.OwnedWindows[0];
        await WaitFor(() => dialog.Yes.Bounds.Width > 0);
        dialog.Click(dialog.CenterOf(accept ? dialog.Yes : dialog.No));
        await WaitFor(() => window.OwnedWindows.Count == 0);

        await ShowsItems(window, accept ? ["B (2).txt", "b.txt"] : ["a.txt", "b.txt"]);
        Assert.Equal("b.txt", File.ReadAllText(PathOf("b.txt")));
    }

    [AvaloniaFact]
    public async Task New_folder_is_numbered_and_can_be_named_at_once()
    {
        _shell.Temp.Folder("New folder");
        var window = await _shell.Open();

        window.Press(Key.N, Ctrl | Shift);
        await WaitFor(() => window.List.IsRenaming, "rename of the new folder");
        Assert.Equal("New folder (2)", window.List.Editor!.SelectedText);
        window.Type("Mine");
        window.Press(Key.Enter);

        await ShowsItems(window, "Mine", "New folder");
        await WaitFor(() => window.Selected() == "Mine", "new folder selected");
    }

    [AvaloniaFact]
    public async Task Copy_and_paste_selects_the_results()
    {
        var target = _shell.Temp.Folder("target");
        var window = await OpenWith("a", "b", "c");
        window.Click("a");
        window.Click("b", Ctrl);
        window.Press(Key.C, Ctrl);

        window.Tabs.Active!.Navigate(target);
        await Loaded(window.Tabs.Active, target);
        window.Press(Key.V, Ctrl);

        await ShowsItems(window, "a", "b");
        await WaitFor(() => window.Selected() == "a b", "copies selected");
        Assert.True(File.Exists(PathOf("a")));
    }

    [AvaloniaFact]
    public async Task Cut_items_are_dimmed_until_they_are_pasted()
    {
        var target = _shell.Temp.Folder("target");
        var window = await OpenWith("a", "b");
        window.Click("a");

        window.Press(Key.X, Ctrl);
        Assert.Contains(PathOf("a"), window.List.CutPaths);

        window.Tabs.Active!.Navigate(target);
        await Loaded(window.Tabs.Active, target);
        window.Press(Key.V, Ctrl);
        await ShowsItems(window, "a");
        await WaitFor(() => window.List.CutPaths.Count == 0, "no cut marks");
        Assert.False(File.Exists(PathOf("a")));

        // A second paste has nothing left to move.
        var requests = _shell.Requests.Count;
        window.Press(Key.V, Ctrl);
        Assert.Equal(requests, _shell.Requests.Count);
    }

    [AvaloniaFact]
    public async Task Cut_marks_go_when_another_program_uses_the_clipboard()
    {
        var window = await OpenWith("a");
        window.Click("a");
        window.Press(Key.X, Ctrl);

        _shell.SetForeignClipboard(new ClipboardFiles([PathOf("other")], true));
        window.ShowCutItems();

        Assert.Empty(window.List.CutPaths);
    }

    [AvaloniaFact]
    public async Task Delete_and_undo()
    {
        var window = await OpenWith("a", "b");
        window.Click("a");

        window.Press(Key.Delete);
        await ShowsItems(window, "b");
        Assert.Equal(FileOperationOptions.None, _shell.Requests[0].Options);
        await WaitFor(() => !_shell.Services.Work.IsAny, "the end of the deletion");

        window.Press(Key.Z, Ctrl);
        await ShowsItems(window, "a", "b");
    }

    [AvaloniaFact]
    public async Task Shift_delete_is_permanent()
    {
        var window = await OpenWith("a");
        window.Click("a");

        window.Press(Key.Delete, Shift);

        await ShowsItems(window);
        Assert.Equal(FileOperationOptions.Permanent, _shell.Requests[0].Options);
    }

    /// <summary>Checks what is offered. Never press Delete here: the drives are the real ones.</summary>
    [AvaloniaFact]
    public async Task Changing_drives_is_not_offered()
    {
        var window = await _shell.Open(Location.ThisPc);
        await WaitFor(() => window.Tabs.Active!.Items.Count > 0, "a drive");
        window.Tabs.Active!.Selection.SelectOnly(0);

        Assert.NotEmpty(window.Selected());
        Assert.False(window.Files.CanChangeSelected);
        Assert.False(window.Files.CanPaste);
    }

    [AvaloniaFact]
    public async Task Commands_from_the_windows_menu_are_done_by_the_app()
    {
        var folder = _shell.Temp.Folder("folder");
        var window = await OpenWith("a", "b");

        _shell.MenuChoice = ShellMenuCommand.Rename;
        window.Click("a", button: MouseButton.Right);
        Assert.Equal([PathOf("a")], _shell.MenuItems);
        Assert.True(window.List.IsRenaming);
        window.Press(Key.Escape);

        _shell.MenuChoice = ShellMenuCommand.Open;
        window.Click("folder", button: MouseButton.Right);
        await Loaded(window.Tabs.Active!, folder);
    }

    [AvaloniaFact]
    public async Task Slow_menu_does_not_appear_for_an_old_selection()
    {
        var window = await OpenWith("a", "b");
        _shell.MenuChoice = ShellMenuCommand.Rename;
        var (first, second) = (new TaskCompletionSource(), new TaskCompletionSource());

        _shell.MenuDelay = first.Task;
        window.Click("a", button: MouseButton.Right);
        window.Click("b");
        first.SetResult();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(window.List.IsRenaming);

        _shell.MenuDelay = second.Task;
        window.Click("b", button: MouseButton.Right);
        second.SetResult();
        await WaitFor(() => window.List.IsRenaming, "rename from the menu that is still wanted");
    }

    [AvaloniaFact]
    public async Task Delete_from_the_windows_menu_can_be_undone()
    {
        var window = await OpenWith("a", "b");
        _shell.MenuChoice = ShellMenuCommand.Delete;

        window.Click("a", button: MouseButton.Right);
        await ShowsItems(window, "b");
        await WaitFor(() => !_shell.Services.Work.IsAny, "the end of the deletion");
        window.Press(Key.Z, Ctrl);

        await ShowsItems(window, "a", "b");
        Assert.Equal("a", File.ReadAllText(PathOf("a")));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Files_are_dropped_after_holding_them_over_a_tab(bool copy)
    {
        var target = _shell.Temp.Folder("target");
        var window = await OpenWith("a");
        window.Tabs.Add(_shell.Services.OpenTab(target), activate: false);
        await Loaded(window.Tabs.All[1], target);
        await WaitFor(() => true);
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile((await window.StorageProvider.TryGetFileFromPathAsync(PathOf("a")))!));
        var keys = copy ? Ctrl : RawInputModifiers.None;
        void Drag(RawDragEventType type, Point at) =>
            window.DragDrop(at, type, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link, keys);

        var tab = window.Strip.Items.ElementAt(1).TranslatePoint(new Point(60, 15), window)!.Value;
        Drag(RawDragEventType.DragEnter, tab);
        Drag(RawDragEventType.DragOver, tab);
        Assert.Same(window.Tabs.All[0], window.Tabs.Active);
        await Task.Delay(600);
        Drag(RawDragEventType.DragOver, tab);
        Assert.Same(window.Tabs.All[1], window.Tabs.Active);

        await WaitFor(() => true);
        var list = window.CenterOf(window.List);
        Drag(RawDragEventType.DragOver, list);
        Drag(RawDragEventType.Drop, list);

        await ShowsItems(window, "a");
        await WaitFor(() => window.Selected() == "a", "result selected");
        Assert.Equal(copy, File.Exists(PathOf("a")));
        Assert.Equal(copy ? FileStepKind.Copy : FileStepKind.Move, Assert.Single(Assert.Single(_shell.Requests).Steps).Kind);
    }

    [AvaloniaFact]
    public async Task Folders_are_pinned_from_the_windows_menu()
    {
        var (one, two) = (_shell.Temp.Folder("one"), _shell.Temp.Folder("two"));
        var window = await OpenWith("file");
        var settings = _shell.Services.Settings;
        settings.Unpin(settings.Pins);
        _shell.MenuChoice = ShellMenuCommand.Pin;

        window.Click("one", button: MouseButton.Right);
        Assert.Equal(PinEntry.Pin, _shell.MenuPin);
        Assert.Equal([one], settings.Pins);

        window.Click("two", Ctrl);
        window.Click("two", button: MouseButton.Right);
        Assert.Equal(PinEntry.Pin, _shell.MenuPin);
        Assert.Equal([one, two], settings.Pins);

        window.Click("two", button: MouseButton.Right);
        Assert.Equal(PinEntry.Unpin, _shell.MenuPin);
        Assert.Empty(settings.Pins);

        _shell.MenuChoice = ShellMenuCommand.None;
        window.Click("file", Ctrl);
        window.Click("file", button: MouseButton.Right);
        Assert.Equal(3, _shell.MenuItems!.Count);
        Assert.Equal(PinEntry.None, _shell.MenuPin);
    }

    [AvaloniaFact]
    public async Task Open_folder_is_pinned_from_the_background_menu()
    {
        var window = await OpenWith("a");
        var settings = _shell.Services.Settings;
        settings.Unpin(settings.Pins);
        _shell.MenuChoice = ShellMenuCommand.Pin;

        window.Click(window.List.TranslatePoint(new Avalonia.Point(200, 300), window)!.Value, button: MouseButton.Right);

        Assert.Equal(PinEntry.Pin, _shell.MenuPin);
        Assert.Equal([_shell.Temp.Location], settings.Pins);
    }

    [AvaloniaFact]
    public async Task Pin_is_removed_on_the_quick_access_page()
    {
        var folder = _shell.Temp.Folder("folder");
        _shell.Services.Settings.Pin(folder);
        var window = await _shell.Open(Fex.Core.Navigation.Location.QuickAccess);
        _shell.MenuChoice = ShellMenuCommand.Pin;

        window.Click("folder", button: MouseButton.Right);

        Assert.Equal(PinEntry.Unpin, _shell.MenuPin);
        await WaitFor(() => !window.Shown().Contains("folder"), "pin gone");
        Assert.True(Directory.Exists(folder.Path));
    }

    [AvaloniaFact]
    public async Task File_created_from_the_background_menu_is_renamed()
    {
        var window = await OpenWith("a");
        _shell.MenuChoice = ShellMenuCommand.New;
        _shell.OnBackgroundMenu = () => _shell.Temp.File("New Text Document.txt");

        window.Click(window.List.TranslatePoint(new Avalonia.Point(200, 300), window)!.Value, button: MouseButton.Right);

        await WaitFor(() => window.List.IsRenaming, "rename of the new file");
        Assert.Equal("New Text Document", window.List.Editor!.SelectedText);
    }

    [AvaloniaFact]
    public async Task Properties_and_dragging_use_the_selection()
    {
        var window = await OpenWith("a", "b", "c");
        window.Click("a");
        window.Click("c", Ctrl);
        string[] expected = [PathOf("a"), PathOf("c")];

        window.Press(Key.Enter, Alt);
        Assert.Equal(expected, _shell.Properties);

        window.Drag(window.PointOf("a"), window.PointOf("a") + new Avalonia.Point(40, 40));
        Assert.Equal(expected, Assert.Single(_shell.Dragged));
        Assert.Equal("a c", window.Selected());
    }

    [Theory]
    [InlineData(@"C:\a.txt", KeyModifiers.None, FileDropEffects.Move)]
    [InlineData(@"c:\a.txt", KeyModifiers.Control, FileDropEffects.Copy)]
    [InlineData(@"D:\a.txt", KeyModifiers.None, FileDropEffects.Copy)]
    [InlineData(@"D:\a.txt", KeyModifiers.Shift, FileDropEffects.Move)]
    [InlineData(@"\\server\share\a.txt", KeyModifiers.None, FileDropEffects.Copy)]
    public void Dropping_moves_on_the_same_drive_and_copies_to_another(string source, KeyModifiers keys, FileDropEffects effect) =>
        Assert.Equal(effect, ExplorerWindow.ChooseEffect(source, (FolderLocation)LocationParser.FromPath(@"C:\target"), keys));
}
