using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Fex.App.Files;
using Fex.App.Windows;
using Fex.Core.Files;
using Fex.Core.Settings;
using static Fex.App.Tests.TestShell;

namespace Fex.App.Tests.Files;

public sealed class FileListTests : IDisposable
{
    private const RawInputModifiers Ctrl = RawInputModifiers.Control, Shift = RawInputModifiers.Shift;

    private readonly TestShell _shell = new();

    public void Dispose() => _shell.Dispose();

    private async Task<ExplorerWindow> OpenWith(params string[] files)
    {
        foreach (var file in files)
            _shell.Temp.File(file, file);
        return await _shell.Open();
    }

    private Task<ExplorerWindow> OpenWithMany(int count) => OpenWith([.. Enumerable.Range(1, count).Select(i => $"f{i:000}")]);

    [AvaloniaTheory]
    [InlineData(FolderViewMode.Details)]
    [InlineData(FolderViewMode.List)]
    [InlineData(FolderViewMode.Tiles)]
    [InlineData(FolderViewMode.SmallIcons)]
    [InlineData(FolderViewMode.MediumIcons)]
    [InlineData(FolderViewMode.LargeIcons)]
    [InlineData(FolderViewMode.ExtraLargeIcons)]
    public void Every_layout_places_and_finds_100000_items(FolderViewMode mode)
    {
        var layout = ItemLayout.Create(mode, 100_000, new Size(900, 600), 760);

        foreach (var index in new[] { 0, 1, 7, 500, 77_777, 99_999 })
        {
            var bounds = layout.Bounds(index);
            Assert.Equal(index, layout.HitTest(bounds.Center));
            Assert.True(bounds.Right <= layout.Extent.Width && bounds.Bottom <= layout.Extent.Height);

            // Whatever is drawn for a screenful around an item includes it, and is a small part of all items.
            var screen = layout.Intersecting(new Rect(bounds.X, bounds.Y, 900, 600)).ToList();
            Assert.Contains(index, screen);
            Assert.InRange(screen.Count, 1, 200);
            foreach (var key in new[] { Key.Up, Key.Down, Key.Left, Key.Right, Key.PageUp, Key.PageDown })
                Assert.InRange(layout.Move(index, key), 0, 99_999);
        }
    }

    [AvaloniaFact]
    public async Task Draws_only_visible_items()
    {
        var window = await OpenWithMany(500);

        await WaitFor(() => window.List.DrawnItems > 0);

        Assert.InRange(window.List.DrawnItems, 10, 40);

        // Reading a folder of this size is measured with the published app. Here only the list matters.
        var items = Enumerable.Range(0, 100_000)
            .Select(i => new FolderItem($"{i:000000}", $@"C:\none\{i:000000}", FileAttributes.Normal, i, default)).ToList();
        window.Tabs.Active!.Selection.SetItems(items, new Dictionary<string, string>(), true);
        (window.List.Tab, window.List.Tab) = (null, window.Tabs.Active);
        await WaitFor(() => window.List.ShownItems.Count == 100_000);
        Assert.InRange(window.List.DrawnItems, 10, 40);
        Assert.InRange(ControlAutomationPeer.CreatePeerForElement(window.List).GetChildren().Count, 10, 40);
    }

    [AvaloniaFact]
    public async Task Selecting_with_the_mouse()
    {
        var window = await OpenWith("a", "b", "c", "d", "e");

        window.Click("b");
        Assert.Equal("b", window.Selected());
        window.Click("d", Shift);
        Assert.Equal("b c d", window.Selected());
        window.Click("c", Ctrl);
        Assert.Equal("b d", window.Selected());
        window.Click("a", Ctrl);
        Assert.Equal("a b d", window.Selected());
        window.Click("b");
        Assert.Equal("b", window.Selected());

        window.Click(window.List.TranslatePoint(new Point(100, 400), window)!.Value);
        Assert.Equal("", window.Selected());
    }

    [AvaloniaFact]
    public async Task Selecting_with_the_keyboard()
    {
        var window = await OpenWith("a", "b", "c", "d", "e");

        window.Press(Key.Down);
        Assert.Equal("a", window.Selected());
        window.Press(Key.Down);
        window.Press(Key.Down, Shift);
        Assert.Equal("b c", window.Selected());
        window.Press(Key.Up, Shift);
        window.Press(Key.Up, Shift);
        Assert.Equal("a b", window.Selected());
        window.Press(Key.End);
        Assert.Equal("e", window.Selected());
        window.Press(Key.Up, Ctrl);
        window.Press(Key.Up, Ctrl);
        window.Press(Key.Space, Ctrl);
        Assert.Equal("c e", window.Selected());
        window.Press(Key.Home, Shift);
        Assert.Equal("a b c", window.Selected());
        window.Press(Key.A, Ctrl);
        Assert.Equal("a b c d e", window.Selected());
        window.Press(Key.Escape);
        Assert.Equal("", window.Selected());
    }

    [AvaloniaFact]
    public async Task Selecting_with_a_rectangle()
    {
        var window = await OpenWith("a", "b", "c", "d", "e");
        Point At(double x, double y) => window.List.TranslatePoint(new Point(x, y), window)!.Value;

        window.Drag(At(850, 5 * 28 + 40), At(500, 3 * 28 + 10));
        Assert.Equal("d e", window.Selected());

        window.Drag(At(850, 5 * 28 + 40), At(500, 4 * 28 + 10), Ctrl);
        Assert.Equal("d", window.Selected());
    }

    [AvaloniaFact]
    public async Task Typing_selects_the_next_match()
    {
        var window = await OpenWith("apple", "banana", "berry", "blue", "Beet");

        window.Type("b");
        Assert.Equal("banana", window.Selected());
        window.Type("e");
        Assert.Equal("Beet", window.Selected());
        window.Type("r");
        Assert.Equal("berry", window.Selected());
    }

    [AvaloniaFact]
    public async Task Typing_the_same_letter_goes_through_the_matches()
    {
        var window = await OpenWith("apple", "banana", "berry", "cherry");

        window.Type("b");
        window.Type("b");
        Assert.Equal("berry", window.Selected());
        window.Type("b");
        Assert.Equal("banana", window.Selected());
    }

    [AvaloniaFact]
    public async Task Keyboard_scrolls_the_focused_item_into_view()
    {
        var window = await OpenWithMany(300);

        window.Press(Key.End);

        Assert.Equal("f300", window.Selected());
        Assert.True(new Rect(window.List.Bounds.Size).Contains(window.List.BoundsOf(299).Center));
        Assert.True(window.FilePane.List.Offset.Y > 5000);
    }

    [AvaloniaFact]
    public async Task Wheel_scrolls_and_with_ctrl_changes_the_view()
    {
        var window = await OpenWithMany(300);
        var center = window.CenterOf(window.List);

        window.MouseWheel(center, new Vector(0, -2));
        Assert.Equal(2 * 3 * DetailsLayout.RowHeight, window.List.Offset.Y);

        window.MouseWheel(center, new Vector(0, 1), Ctrl);
        Assert.Equal(FolderViewMode.List, window.Tabs.Active!.View.Mode);
    }

    [AvaloniaFact]
    public async Task Changing_the_view_keeps_the_selection()
    {
        var window = await OpenWith("a", "b", "c");
        window.Click("b");

        foreach (var mode in Enum.GetValues<FolderViewMode>())
        {
            window.Tabs.Active!.SetMode(mode);
            await WaitFor(() => true);
            Assert.Equal("b", window.Selected());
            Assert.Equal(mode == FolderViewMode.Details, window.FilePane.Header.IsVisible);
        }

        // The same items can still be clicked in the last one.
        window.Click("c");
        Assert.Equal("c", window.Selected());
    }

    [AvaloniaFact]
    public async Task Clicking_a_header_sorts_and_reverses_and_keeps_the_selection()
    {
        _shell.Temp.File("a", "333");
        _shell.Temp.File("b", "1");
        _shell.Temp.File("c", "22");
        var window = await _shell.Open();
        window.Click("c");
        Point Header(SortColumn column) =>
            window.CenterOf(window.FilePane.Header.Children.OfType<DetailsHeader.HeaderCell>().Single(c => c.Column == column));

        window.Click(Header(SortColumn.Size));
        await ShowsItems(window, "b", "c", "a");
        window.Click(Header(SortColumn.Size));
        await ShowsItems(window, "a", "c", "b");
        Assert.Equal("c", window.Selected());
    }

    [AvaloniaFact]
    public async Task Columns_can_be_resized_fitted_and_moved()
    {
        var window = await OpenWith("a", new string('w', 90));
        var header = window.FilePane.Header;
        Point Edge(SortColumn column) => window.CenterOf(header.Children.OfType<DetailsHeader.Edge>().Single(c => c.Column == column));
        double WidthOf(SortColumn column) => DetailsColumns.Of(window.Tabs.Active!.View).Single(c => c.Column == column).Width;
        await WaitFor(() => true);

        var before = WidthOf(SortColumn.Name);
        window.Drag(Edge(SortColumn.Name), Edge(SortColumn.Name) + new Point(60, 0));
        Assert.Equal(before + 60, WidthOf(SortColumn.Name));
        await WaitFor(() => true);

        var edge = Edge(SortColumn.Name);
        window.Click(edge);
        window.Click(edge);
        Assert.True(WidthOf(SortColumn.Name) > 500, $"{WidthOf(SortColumn.Name)}");
        window.Tabs.Active!.SetView(DetailsColumns.Resize(window.Tabs.Active.View, SortColumn.Name, 200));
        await WaitFor(() => true);

        var type = window.CenterOf(header.Children.OfType<DetailsHeader.HeaderCell>().Single(c => c.Column == SortColumn.Type));
        window.Drag(type, window.CenterOf(header.Children.OfType<DetailsHeader.HeaderCell>().Single(c => c.Column == SortColumn.Name)));
        Assert.Equal(
            [SortColumn.Type, SortColumn.Name, SortColumn.Modified, SortColumn.Size],
            DetailsColumns.Of(window.Tabs.Active.View).Select(c => c.Column));
    }

    [AvaloniaFact]
    public async Task Changes_above_do_not_move_what_is_visible()
    {
        var window = await OpenWithMany(200);
        window.List.Offset = new Vector(0, 100 * DetailsLayout.RowHeight + 5);
        window.Click("f105");
        double Top(string name) => window.List.BoundsOf(window.Tabs.Active!.Selection.IndexOf(name)).Y;
        var before = Top("f105");

        _shell.Temp.File("a-new-one");
        _shell.Temp.File("a-new-two");
        await WaitFor(() => window.Tabs.Active!.Items.Count == 202);
        Assert.Equal(before, Top("f105"));

        File.Delete(Path.Combine(_shell.Temp.Path, "f003"));
        await WaitFor(() => window.Tabs.Active!.Items.Count == 201);
        Assert.Equal(before, Top("f105"));
        Assert.Equal("f105", window.Selected());
    }

    [AvaloniaFact]
    public async Task Changes_inside_the_visible_area_keep_the_selection()
    {
        var window = await OpenWithMany(200);
        window.List.Offset = new Vector(0, 100 * DetailsLayout.RowHeight);
        window.Click("f105");
        double Top(string name) => window.List.BoundsOf(window.Tabs.Active!.Selection.IndexOf(name)).Y;
        var (first, selected) = (Top("f102"), Top("f105"));

        // The first visible item disappears, one is inserted, and the selected one gets another name.
        File.Delete(Path.Combine(_shell.Temp.Path, "f101"));
        _shell.Temp.File("f103-new");
        await WaitFor(() => window.Tabs.Active!.Selection.IndexOf("f103-new") >= 0 && window.Tabs.Active!.Selection.IndexOf("f101") < 0);
        Assert.Equal(first, Top("f102"));
        Assert.Equal(selected + DetailsLayout.RowHeight, Top("f105"));

        File.Move(Path.Combine(_shell.Temp.Path, "f105"), Path.Combine(_shell.Temp.Path, "f105x"));
        await WaitFor(() => window.Tabs.Active!.Selection.IndexOf("f105x") >= 0);
        Assert.Equal("f105x", window.Selected());
    }

    [AvaloniaFact]
    public async Task Filter_box_and_status_bar()
    {
        _shell.Temp.File("Report 1.txt", new string('x', 1000));
        _shell.Temp.File("report 2.txt", new string('x', 500));
        _shell.Temp.File("other.txt");
        var window = await _shell.Open();
        Assert.Equal("3 items", window.Status);

        window.Press(Key.F, Ctrl);
        window.Type("report");
        await ShowsItems(window, "Report 1.txt", "report 2.txt");
        window.Press(Key.Enter);
        window.Press(Key.A, Ctrl);
        Assert.Equal("2 items     2 items selected  1,46 KB", window.Status!.Replace('.', ','));

        window.Press(Key.F3);
        window.Press(Key.Escape);
        await ShowsItems(window, "other.txt", "Report 1.txt", "report 2.txt");
    }

    [AvaloniaFact]
    public async Task Hidden_items_appear_in_all_tabs()
    {
        File.SetAttributes(_shell.Temp.File("hidden"), FileAttributes.Hidden);
        File.SetAttributes(_shell.Temp.File("system"), FileAttributes.Hidden | FileAttributes.System);
        _shell.Temp.File("normal");
        var first = await _shell.Open();
        var second = await _shell.Open();
        Assert.Equal("normal", first.Shown());

        _shell.Services.Settings.Update(s => s with { ShowHiddenItems = true });

        await ShowsItems(first, "hidden", "normal");
        await ShowsItems(second, "hidden", "normal");
        foreach (var file in new[] { "hidden", "system" })
            File.SetAttributes(Path.Combine(_shell.Temp.Path, file), FileAttributes.Normal);
    }

    [AvaloniaFact]
    public async Task Folder_view_is_remembered()
    {
        var folder = _shell.Temp.Folder("sub");
        _shell.Temp.File(@"sub\a", "1");
        _shell.Temp.File(@"sub\b", "22");
        var window = await _shell.Open(folder);
        window.Tabs.Active!.SetMode(FolderViewMode.LargeIcons);
        window.Tabs.Active.SetView(window.Tabs.Active.View with { SortColumn = SortColumn.Size, Descending = true });

        var other = await _shell.Open(folder);

        Assert.Equal(FolderViewMode.LargeIcons, other.Tabs.Active!.View.Mode);
        await ShowsItems(other, "b", "a");
        Assert.Equal(FolderViewMode.Details, (await _shell.Open()).Tabs.Active!.View.Mode);
    }

    [AvaloniaFact]
    public async Task Opening_files_and_folders()
    {
        var file = _shell.Temp.File("file.txt");
        var folder = _shell.Temp.Folder("folder");
        var window = await _shell.Open();

        window.Click("file.txt");
        window.Click("file.txt");
        Assert.Equal([file], _shell.Opened);

        window.Click("folder");
        window.Press(Key.Enter);
        await Loaded(window.Tabs.Active!, folder);
        Assert.Equal([file], _shell.Opened);
    }

    [AvaloniaFact]
    public async Task Screen_readers_see_names_and_selection()
    {
        var window = await OpenWithMany(300);
        var peer = ControlAutomationPeer.CreatePeerForElement(window.List);
        var items = peer.GetChildren();

        Assert.InRange(items.Count, 10, 40);
        Assert.Equal("f001", items[0].GetName());
        Assert.Equal(AutomationControlType.ListItem, items[0].GetAutomationControlType());
        Assert.Equal((1, 300), (items[0].GetPositionInSet(), items[0].GetSizeOfSet()));
        var item = items[2].GetProvider<ISelectionItemProvider>()!;
        Assert.False(item.IsSelected);

        item.Select();

        Assert.True(item.IsSelected);
        Assert.Equal("f003", window.Selected());
        Assert.Equal("f003", Assert.Single(peer.GetProvider<ISelectionProvider>()!.GetSelection()).GetName());
        Assert.True(items[2].HasKeyboardFocus());
        Assert.False(items[2].IsOffscreen());
        var place = items[2].ToScreen(items[2].GetBoundingRectangle())!.Value;
        Assert.Equal(window.List.PointToScreen(window.List.BoundsOf(2).TopLeft).Y, place.Y);
        Assert.True(place.Width > 100);

        var root = ControlAutomationPeer.CreatePeerForElement(window).GetProvider<IRootProvider>()!;
        var announced = new List<string?>();
        root.FocusChanged += (_, _) => announced.Add(root.GetFocus()?.GetName());
        window.Press(Key.End);
        Assert.Contains(peer.GetChildren(), c => c.GetName() == "f300" && c.HasKeyboardFocus());
        await WaitFor(() => announced.Contains("f300"), "announcement of the item");
        window.FilterBox.Focus();
        Assert.Equal("Filter this folder", root.GetFocus()?.GetName());
    }

    [Theory]
    [InlineData(0, "0 bytes")]
    [InlineData(1023, "1023 bytes")]
    [InlineData(1024, "1.00 KB")]
    [InlineData(1536 * 1024, "1.50 MB")]
    [InlineData(1023L * 1024 * 1024, "0.99 GB")]
    [InlineData(123L * 1024 * 1024 * 1024, "123 GB")]
    public void Sizes(long bytes, string expected) => Assert.Equal(expected, ItemText.Size(bytes).Replace(',', '.'));
}
