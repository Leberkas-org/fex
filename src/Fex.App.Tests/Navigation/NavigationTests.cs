using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Fex.App.Windows;
using Fex.Core.Files;
using static Fex.App.Tests.TestShell;
using Location = Fex.Core.Navigation.Location;

namespace Fex.App.Tests.Navigation;

public sealed class NavigationTests : IDisposable
{
    private const RawInputModifiers Ctrl = RawInputModifiers.Control, Alt = RawInputModifiers.Alt;

    private readonly TestShell _shell = new();

    public void Dispose() => _shell.Dispose();

    private static void Enter(ExplorerWindow window, string address)
    {
        window.Press(Key.D, Alt);
        window.Type(address);
        window.Press(Key.Enter);
    }

    [AvaloniaFact]
    public async Task Going_back_restores_selection_and_scroll_position()
    {
        for (var i = 0; i < 200; i++)
            _shell.Temp.Folder($"folder {i:000}");
        var window = await _shell.Open();
        var tab = window.Tabs.Active!;
        var inside = _shell.Temp.Location.Child("folder 105");
        window.List.Offset = new Avalonia.Vector(0, 2800);
        window.Click("folder 105");
        window.Press(Key.Enter);
        await Loaded(tab, inside);

        window.Press(Key.Back);

        await Loaded(tab, _shell.Folder);
        await WaitFor(() => tab.Items.Count == 200);
        Assert.Equal("folder 105", window.Selected());
        Assert.Equal(2800, window.List.Offset.Y);

        window.Press(Key.Right, Alt);
        await Loaded(tab, inside);
        window.Press(Key.Up, Alt);
        await Loaded(tab, _shell.Folder);
        await WaitFor(() => window.Selected() == "folder 105");
    }

    [AvaloniaFact]
    public async Task Address_shows_segments_that_can_be_clicked()
    {
        var folder = _shell.Temp.Folder("sub");
        var window = await _shell.Open(folder);
        var parent = window.Address.Segments.Children.OfType<Button>()
            .Single(b => b.Content is TextBlock { Text: var t } && t == _shell.Folder.DisplayName);

        window.Click(window.CenterOf(parent));

        await Loaded(window.Tabs.Active!, _shell.Folder);
    }

    [AvaloniaFact]
    public async Task Arrow_of_a_segment_lists_its_subfolders()
    {
        var (one, two) = (_shell.Temp.Folder("one"), _shell.Temp.Folder("two"));
        _shell.Temp.File("file");
        var window = await _shell.Open(one);
        var arrow = window.Address.Segments.Children.OfType<Button>().Single(b =>
            Avalonia.Automation.AutomationProperties.GetName(b) == $"Folders in {_shell.Folder.DisplayName}");
        List<MenuItem> Entries() => [.. window.GetVisualDescendants().OfType<MenuItem>()];
        static string? TextOf(MenuItem item) => (item.Header as TextBlock)?.Text;

        window.Click(window.CenterOf(arrow));
        await WaitFor(() => Entries().Count > 0, "the menu");

        Assert.Equal(["one", "two"], Entries().Select(TextOf));
        window.Click(window.CenterOf(Entries().Single(e => TextOf(e) == "two")));
        await Loaded(window.Tabs.Active!, two);
    }

    [AvaloniaFact]
    public async Task Typed_address_with_an_environment_variable()
    {
        var folder = _shell.Temp.Folder("sub");
        Environment.SetEnvironmentVariable("FEX_TEST_FOLDER", _shell.Temp.Path);
        var window = await _shell.Open();

        Enter(window, @"%FEX_TEST_FOLDER%\sub");

        await Loaded(window.Tabs.Active!, folder);
        Assert.False(window.Address.Editor.IsVisible);
        Assert.True(window.List.IsFocused);
    }

    [AvaloniaFact]
    public async Task Editing_the_address_selects_all_and_escape_gives_up()
    {
        var window = await _shell.Open();

        window.Press(Key.L, Ctrl);

        Assert.True(window.Address.Editor.IsFocused);
        Assert.Equal(_shell.Temp.Path, window.Address.Editor.SelectedText);
        window.Type("x");
        window.Press(Key.Escape);
        Assert.False(window.Address.Editor.IsVisible);
        Assert.Equal(_shell.Folder, window.Tabs.Active!.Location);
    }

    [AvaloniaTheory]
    [InlineData("shell:RecycleBinFolder", "not supported")]
    [InlineData(@"C:\this folder does not exist", "this folder does not exist")]
    public async Task Failed_navigation_explains_and_stays(string address, string message)
    {
        var window = await _shell.Open();

        Enter(window, address);

        await WaitFor(() => window.ErrorText is not null, "an error");
        Assert.Contains(message, window.ErrorText);
        Assert.Equal(_shell.Folder, window.Tabs.Active!.Location);
        Assert.False(window.Tabs.Active.CanGoBack);
    }

    [AvaloniaFact]
    public async Task Expanding_a_folder_in_the_tree_does_not_navigate()
    {
        var window = await _shell.Open(Location.ThisPc);
        var pane = window.Navigation;
        await WaitFor(() => pane.Nodes.Any(n => n.Title.EndsWith("(C:)", StringComparison.Ordinal)), "drive C in the tree");
        var drive = pane.Nodes.First(n => n.Title.EndsWith("(C:)", StringComparison.Ordinal));

        await pane.Expand(drive);

        Assert.Contains(pane.Nodes, n => n.Parent == drive && n.Title == "Windows");
        Assert.Equal(Location.ThisPc, window.Tabs.Active!.Location);
        pane.Collapse(drive);
        Assert.DoesNotContain(pane.Nodes, n => n.Parent == drive);
    }

    [AvaloniaFact]
    public async Task Clicking_a_folder_in_the_pane_opens_it_in_the_current_tab()
    {
        var folder = _shell.Temp.Folder("Pinned");
        var window = await _shell.Open();
        var tab = window.Tabs.Active!;
        window.TogglePin(folder);
        int Row() => window.Navigation.Nodes.ToList().FindIndex(n => n.Location.Equals(folder));
        await WaitFor(() => Row() >= 0 && window.Navigation.ContainerFromIndex(Row()) is { Bounds.Width: > 0 }, "pin in the pane");

        window.Click(window.CenterOf(window.Navigation.ContainerFromIndex(Row())!));

        await Loaded(tab, folder);
        Assert.Same(tab, Assert.Single(window.Tabs.All));
    }

    [AvaloniaFact]
    public async Task Pins_change_in_all_windows()
    {
        var folder = _shell.Temp.Folder("Pinned");
        var (first, second) = (await _shell.Open(), await _shell.Open(Location.QuickAccess));
        bool InTree(ExplorerWindow w) => w.Navigation.Nodes.Any(n => n.Depth == 1 && n.Location.Equals(folder));

        first.TogglePin(folder);
        await WaitFor(() => InTree(first) && InTree(second) && second.Shown().Contains("Pinned"), "pin everywhere");

        second.TogglePin(folder);
        await WaitFor(() => !InTree(first) && !InTree(second) && !second.Shown().Contains("Pinned"), "pin gone everywhere");
        Assert.True(Directory.Exists(folder.Path));
    }

    /// <summary>Drags to a row of the navigation pane, and drops there if that is accepted.</summary>
    private static async Task<(DragDropEffects Over, double? Line)> DragToRow(
        ExplorerWindow window, int row, double height, DragDropEffects allowed, params string[] paths)
    {
        var data = new DataTransfer();
        foreach (var path in paths)
        {
            IStorageItem? item = Directory.Exists(path)
                ? await window.StorageProvider.TryGetFolderFromPathAsync(path)
                : await window.StorageProvider.TryGetFileFromPathAsync(path);
            data.Add(DataTransferItem.CreateFile(item!));
        }

        var over = DragDropEffects.None;
        void Note(object? sender, DragEventArgs e) => over = e.DragEffects;
        window.AddHandler(DragDrop.DragOverEvent, Note, handledEventsToo: true);
        var container = window.Navigation.ContainerFromIndex(row)!;
        var point = container.TranslatePoint(new Avalonia.Point(40, container.Bounds.Height * height), window)!.Value;
        window.DragDrop(point, RawDragEventType.DragEnter, data, allowed);
        window.DragDrop(point, RawDragEventType.DragOver, data, allowed);
        var line = window.Navigation.DropLine;
        window.DragDrop(point, over == DragDropEffects.None ? RawDragEventType.DragLeave : RawDragEventType.Drop, data, allowed);
        window.RemoveHandler(DragDrop.DragOverEvent, Note);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Null(window.Navigation.DropLine);
        return (over, line);
    }

    [AvaloniaFact]
    public async Task Folders_are_pinned_by_dropping_them_on_quick_access()
    {
        const DragDropEffects all = DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;
        var (a, b, x, y) = (_shell.Temp.Folder("a"), _shell.Temp.Folder("b"), _shell.Temp.Folder("x"), _shell.Temp.Folder("y"));
        var file = _shell.Temp.File("file");
        var settings = _shell.Services.Settings;
        settings.Unpin(settings.Pins);
        settings.Pin([a, b]);
        var window = await _shell.Open();
        Task Shows(params Location[] pins) => WaitFor(
            () => window.Navigation.Nodes.Skip(1).Take(pins.Length + 1).Select(n => n.Location).SequenceEqual([.. pins, Location.ThisPc]),
            "pins in the pane");
        await Shows(a, b);
        double Top(int row) => window.Navigation.ContainerFromIndex(row)!.TranslatePoint(default, window.Navigation)!.Value.Y;
        var (second, thisPc) = (Top(2), Top(3));

        // The lower half of the first pin and the upper half of the second one are the same position.
        Assert.Equal((DragDropEffects.Link, second), await DragToRow(window, 1, 0.8, all, x.Path));
        Assert.Equal([a, x, b], settings.Pins);
        await Shows(a, x, b);

        // The heading stands for the end, and a pinned folder moves.
        await DragToRow(window, 0, 0.5, all, a.Path, y.Path);
        Assert.Equal([x, b, a, y], settings.Pins);
        await Shows(x, b, a, y);
        await DragToRow(window, 1, 0.2, all, y.Path);
        Assert.Equal([y, x, b, a], settings.Pins);
        await Shows(y, x, b, a);

        // Files, other parts of the pane and sources that would only move are refused.
        Assert.Equal((DragDropEffects.None, null), await DragToRow(window, 1, 0.5, all, x.Path, file));
        Assert.Equal((DragDropEffects.None, null), await DragToRow(window, 5, 0.5, all, x.Path));
        Assert.Equal((DragDropEffects.None, null), await DragToRow(window, 1, 0.5, DragDropEffects.Move, x.Path));
        Assert.Equal([y, x, b, a], settings.Pins);

        Assert.True(thisPc > second);
        Assert.Empty(_shell.Requests);
        Assert.All([a, b, x, y], f => Assert.True(Directory.Exists(f.Path)));
    }

    [AvaloniaFact]
    public async Task This_pc_shows_drives_with_label_and_space()
    {
        var window = await _shell.Open(Location.ThisPc);
        await WaitFor(() => window.Tabs.Active!.Items.OfType<DriveItem>().Any(d => d.IsReady), "a drive");

        var drive = window.Tabs.Active!.Items.OfType<DriveItem>().First(d => d.IsReady);

        Assert.True(drive.Free >= 0 && drive.Total >= drive.Free);
        Assert.EndsWith($"({drive.Name})", window.List.NameOf(drive));
    }
}
