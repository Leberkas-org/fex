using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Fex.App.Services;
using Fex.App.Tabs;
using Fex.Core.Folders;
using Fex.Core.Settings;

namespace Fex.App.Files;

/// <summary>
/// Shows the items of a tab in any view. Draws only what is visible, so the number of items does not matter.
/// </summary>
public sealed class FileListView : Control, IImageConsumer
{
    private const double TextSize = 12, DragDistance = 5;
    private static readonly TimeSpan TypingPause = TimeSpan.FromSeconds(1);
    private static readonly Typeface Font = new("Segoe UI Variable Text, Segoe UI");

    private enum PointerAction
    {
        None,

        /// <summary>Pressed on an item: becomes a drag when the pointer moves.</summary>
        Item,

        /// <summary>Like <see cref="Item"/>, but only that item stays selected if it is released without a drag.</summary>
        SelectedItem,
        Rectangle,
    }

    private readonly record struct TextKey(string Text, double Width, int Lines, IBrush Brush, bool Center, bool Right);

    private readonly ImageCache _images;
    private readonly SettingsStore _settings;
    private readonly IFileTypeNames _typeNames;
    private readonly Dictionary<TextKey, TextLayout> _texts = [];
    private TabViewModel? _tab;
    private IReadOnlyList<FolderItem> _shown = [];
    private double _offset;
    private double _sideOffset;
    private int _hovered = -1;
    private int _dropTarget = -1;
    private IReadOnlySet<string> _cut = new HashSet<string>();

    private PointerAction _action;
    private Point _pressed;
    private Point _pointer;
    private Rect? _rectangle;
    private IReadOnlyCollection<string> _beforeRectangle = [];
    private DispatcherTimer? _autoScroll;

    private string _typed = "";
    private long _lastTyped;

    private TextBox? _editor;
    private string? _editing;
    private Action<string>? _finishEditing;

    public FileListView(ImageCache images, SettingsStore settings, IFileTypeNames typeNames)
    {
        _images = images;
        _settings = settings;
        _typeNames = typeNames;
        Focusable = true;
        ClipToBounds = true;
        FocusAdorner = null;
        Palette.Current.Changed += OnPaletteChanged;
    }

    /// <summary>Opens the selected items.</summary>
    public event Action? OpenRequested;

    public event Action<FolderItem>? OpenInNewTabRequested;

    /// <summary>True for the empty area.</summary>
    public event Action<bool, KeyModifiers, Point?>? MenuRequested;

    /// <summary>The user drags the selected items.</summary>
    public event Action? DragRequested;

    /// <summary>One step larger (1) or smaller (-1).</summary>
    public event Action<int>? ZoomRequested;

    public event Action? SelectionShown;

    /// <summary>Extent, viewport or offset.</summary>
    public event Action? ScrollChanged;

    public TabViewModel? Tab
    {
        get => _tab;
        set
        {
            if (_tab == value)
                return;
            CancelRename();
            if (_tab is not null)
            {
                _tab.ItemsChanged -= OnItemsChanged;
                _tab.SelectionChanged -= OnSelectionChanged;
                _tab.ViewChanged -= OnViewChanged;
            }

            _tab = value;
            _shown = value?.Items ?? [];
            _action = PointerAction.None;
            _rectangle = null;
            _hovered = _dropTarget = -1;
            if (value is not null)
            {
                value.ItemsChanged += OnItemsChanged;
                value.SelectionChanged += OnSelectionChanged;
                value.ViewChanged += OnViewChanged;
                _offset = value.ScrollOffset;
            }

            Update();
        }
    }

    public ItemLayout Layout => ItemLayout.Create(
        View.Mode, _shown.Count, Bounds.Size, DetailsColumns.TotalWidth(View));

    /// <summary>Scroll position. Only one direction is used, except for wide columns in the details view.</summary>
    public Vector Offset
    {
        get => Layout.ScrollsHorizontally ? new Vector(_offset, 0) : new Vector(_sideOffset, _offset);
        set
        {
            var layout = Layout;
            _offset = layout.ScrollsHorizontally ? value.X : value.Y;
            _sideOffset = layout.ScrollsHorizontally ? 0 : value.X;
            Update();
        }
    }

    /// <summary>Full paths of items to dim because they were cut.</summary>
    public IReadOnlySet<string> CutPaths
    {
        get => _cut;
        set
        {
            _cut = value;
            InvalidateVisual();
        }
    }

    public bool IsRenaming => _editor is not null;

    /// <summary>Number of items drawn in the last frame.</summary>
    public int DrawnItems { get; private set; }

    internal TextBox? Editor => _editor;

    private FolderView View => _tab?.View ?? FolderView.Default;

    private SelectionModel? Selection => _tab?.Selection;

    public void OnImageLoaded() => InvalidateVisual();

    public void ScrollIntoView(int index)
    {
        if (index < 0 || index >= _shown.Count)
            return;
        var layout = Layout;
        var bounds = layout.Bounds(index);
        var (start, end, size) = layout.ScrollsHorizontally
            ? (bounds.Left, bounds.Right, Bounds.Width)
            : (bounds.Top, bounds.Bottom, Bounds.Height);
        if (start < _offset)
            _offset = start;
        else if (end > _offset + size)
            _offset = Math.Min(start, end - size);
        Update();
    }

    /// <summary>Where an item is on the control, whether visible or not.</summary>
    public Rect BoundsOf(int index) => Layout.Bounds(index).Translate(-Offset);

    // Changes

    private void OnItemsChanged(ItemsChange change)
    {
        var (before, beforeLayout, beforeOffset) = (_shown, Layout, _offset);
        _shown = _tab!.Items;
        _hovered = -1;

        switch (change)
        {
            case ItemsChange.Navigated:
                _offset = _tab.ScrollOffset;
                if (_offset == 0 && Selection!.FocusedIndex is >= 0 and var focused)
                    ScrollIntoView(focused);
                break;
            case ItemsChange.Updated:
                KeepInPlace(before, beforeLayout, beforeOffset);
                break;
            case ItemsChange.Rearranged:
                if (Selection!.FocusedIndex >= 0)
                    ScrollIntoView(Selection.FocusedIndex);
                break;
        }

        if (_editing is not null && Selection!.IndexOf(_editing) < 0)
            CancelRename();
        Update();
    }

    /// <summary>Items added or removed above must not move those the user is looking at.</summary>
    private void KeepInPlace(IReadOnlyList<FolderItem> before, ItemLayout beforeLayout, double beforeOffset)
    {
        if (beforeOffset <= 0)
            return;
        var visible = beforeLayout.ScrollsHorizontally
            ? new Rect(beforeOffset, 0, Bounds.Width, Bounds.Height)
            : new Rect(0, beforeOffset, Bounds.Width, Bounds.Height);
        foreach (var old in beforeLayout.Intersecting(visible))
        {
            var index = Selection!.IndexOf(before[old].Name);
            if (index < 0)
                continue;
            var (was, now) = (beforeLayout.Bounds(old), Layout.Bounds(index));
            _offset = beforeOffset + (beforeLayout.ScrollsHorizontally ? now.X - was.X : now.Y - was.Y);
            return;
        }
    }

    private void OnViewChanged()
    {
        if (Selection!.FocusedIndex >= 0)
            ScrollIntoView(Selection.FocusedIndex);
        Update();
    }

    private void OnSelectionChanged()
    {
        InvalidateVisual();
        SelectionShown?.Invoke();
    }

    private void OnPaletteChanged()
    {
        ClearTexts();
        InvalidateVisual();
    }

    private void Update()
    {
        var layout = Layout;
        var (extent, size) = layout.ScrollsHorizontally
            ? (layout.Extent.Width, Bounds.Width)
            : (layout.Extent.Height, Bounds.Height);

        // While a folder is still being read, its remembered position may not exist yet.
        if (Bounds.Height > 0)
        {
            _offset = Math.Clamp(_offset, 0, Math.Max(0, extent - size));
            _sideOffset = Math.Clamp(_sideOffset, 0, Math.Max(0, layout.Extent.Width - Bounds.Width));
            if (_tab is not null && _shown.Count > 0 && !_tab.IsLoading)
                _tab.ScrollOffset = _offset;
        }

        InvalidateArrange();
        InvalidateVisual();
        ScrollChanged?.Invoke();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Update();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Palette.Current.Changed -= OnPaletteChanged;
        ClearTexts();
        Tab = null;
    }

    // Drawing

    public override void Render(DrawingContext context)
    {
        // Also makes the empty area react to the pointer.
        context.FillRectangle(Palette.Current.Content, new Rect(Bounds.Size));
        if (_tab is null || Selection is not { } selection)
            return;

        if (_texts.Count > 2000)
            ClearTexts();

        var layout = Layout;
        var offset = Offset;
        var visible = new Rect(offset.X, offset.Y, Bounds.Width, Bounds.Height);
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var iconPixels = (int)Math.Round(layout.IconSize * scale);
        var withThumbnails = View.Mode is FolderViewMode.MediumIcons or FolderViewMode.LargeIcons
            or FolderViewMode.ExtraLargeIcons or FolderViewMode.Tiles;
        var extensions = _settings.Current.ShowExtensions;
        var paths = new HashSet<string>();
        var drawn = 0;

        foreach (var index in layout.Intersecting(visible))
        {
            var item = _shown[index];
            var bounds = layout.Bounds(index).Translate(-offset);
            var isSelected = selection.IsSelected(item);
            drawn++;
            paths.Add(item.Path);

            DrawBackground(context, bounds, index, isSelected, IsFocused && selection.Focused == item.Name);

            var image = _images.Get(item, iconPixels, withThumbnails, this);
            using (item.IsHidden || _cut.Contains(item.Path) ? context.PushOpacity(0.5) : default(IDisposable))
            {
                var name = item.Name == _editing ? "" : ItemText.Name(item, extensions, _typeNames.GetTypeName);
                var brush = isSelected ? Palette.Current.SelectedText : Palette.Current.Text;
                if (layout is DetailsLayout)
                    DrawDetails(context, bounds, item, name, image, brush);
                else
                    DrawItem(context, bounds, layout, item, name, image, brush);
            }
        }

        DrawnItems = drawn;
        _images.Release(this, paths);

        if (_shown.Count == 0 && !_tab.IsLoading)
        {
            var text = Text(_tab.Filter.Length > 0 ? "No items match your filter." : "This folder is empty.",
                Math.Max(1, Bounds.Width - 20), 1, Palette.Current.SecondaryText, center: true);
            text.Draw(context, new Point(10, 24));
        }

        if (_rectangle is { } rectangle)
        {
            var area = rectangle.Translate(-offset);
            using (context.PushOpacity(0.25))
                context.FillRectangle(Palette.Current.Accent, area);
            context.DrawRectangle(new Pen(Palette.Current.Accent), area.Deflate(0.5));
        }
    }

    private void DrawBackground(DrawingContext context, Rect bounds, int index, bool isSelected, bool isFocused)
    {
        var palette = Palette.Current;
        var area = bounds.Deflate(new Thickness(2, 1));
        if (isSelected || index == _dropTarget)
            context.DrawRectangle(palette.Selected, null, area, 4, 4);
        if (index == _hovered)
            context.DrawRectangle(palette.Hover, palette.IsContrast ? new Pen(palette.Accent) : null, area, 4, 4);
        if (isFocused)
            context.DrawRectangle(null, new Pen(palette.IsContrast ? palette.Text : palette.Accent), area.Deflate(0.5), 4, 4);
    }

    private void DrawDetails(DrawingContext context, Rect bounds, FolderItem item, string name, Bitmap? image, IBrush brush)
    {
        var x = bounds.X;
        foreach (var column in DetailsColumns.Of(View))
        {
            var cell = new Rect(x, bounds.Y, column.Width, bounds.Height);
            x += column.Width;
            if (cell.Right < 0 || cell.X > Bounds.Width)
                continue;

            if (column.Column == SortColumn.Name)
            {
                DrawIcon(context, item, image, new Rect(cell.X + 10, cell.Y + (cell.Height - 16) / 2, 16, 16));
                DrawLine(context, name, cell.WithX(cell.X + 32).WithWidth(cell.Width - 38), brush);
                continue;
            }

            var text = column.Column switch
            {
                SortColumn.Modified => ItemText.Date(item.Modified),
                SortColumn.Type => _typeNames.GetTypeName(item),
                _ => item is DriveItem drive ? DriveSpace(drive) : ItemText.SizeInKilobytes(item),
            };
            DrawLine(
                context, text, cell.WithX(cell.X + 6).WithWidth(cell.Width - 12),
                ReferenceEquals(brush, Palette.Current.Text) ? Palette.Current.SecondaryText : brush,
                right: column.Column == SortColumn.Size);
        }
    }

    private void DrawItem(
        DrawingContext context, Rect bounds, ItemLayout layout, FolderItem item, string name, Bitmap? image, IBrush brush)
    {
        var size = layout.IconSize;
        if (layout is GridLayout { IsTile: false })
        {
            DrawIcon(context, item, image, new Rect(bounds.X + (bounds.Width - size) / 2, bounds.Y + 6, size, size));
            var text = Text(name, bounds.Width - 8, 2, brush, center: true);
            text.Draw(context, new Point(bounds.X + 4, bounds.Y + size + 10));
            return;
        }

        DrawIcon(context, item, image, new Rect(bounds.X + 8, bounds.Y + (bounds.Height - size) / 2, size, size));
        var textArea = new Rect(bounds.X + size + 14, bounds.Y, bounds.Width - size - 20, bounds.Height);
        if (size <= 16)
        {
            DrawLine(context, name, textArea, brush);
            return;
        }

        // A tile has two further lines: type and size, or the space on a drive.
        var line = textArea.Height / 3;
        var secondary = ReferenceEquals(brush, Palette.Current.Text) ? Palette.Current.SecondaryText : brush;
        DrawLine(context, name, textArea.WithHeight(line), brush);
        if (item is DriveItem { IsReady: true, Total: > 0 } drive)
        {
            var bar = new Rect(textArea.X, textArea.Y + line + line / 2 - 5, textArea.Width, 10);
            var used = (double)(drive.Total - drive.Free) / drive.Total;
            context.DrawRectangle(Palette.Current.Pressed, new Pen(Palette.Current.Line), bar);
            context.FillRectangle(used > 0.9 ? Palette.Current.Error : Palette.Current.Accent, bar.WithWidth(bar.Width * used));
            DrawLine(context, DriveSpace(drive), textArea.WithY(textArea.Y + 2 * line).WithHeight(line), secondary);
        }
        else
        {
            DrawLine(context, _typeNames.GetTypeName(item), textArea.WithY(textArea.Y + line).WithHeight(line), secondary);
            if (!item.IsFolder)
                DrawLine(context, ItemText.Size(item.Size), textArea.WithY(textArea.Y + 2 * line).WithHeight(line), secondary);
        }
    }

    private static string DriveSpace(DriveItem drive) =>
        drive.IsReady ? $"{ItemText.Size(drive.Free)} free of {ItemText.Size(drive.Total)}" : "";

    private static void DrawIcon(DrawingContext context, FolderItem item, Bitmap? image, Rect area)
    {
        if (image is null)
        {
            context.DrawRectangle(Palette.Current.Hover, null, area.Deflate(area.Width / 8), 2, 2);
            return;
        }

        // Thumbnails keep their proportions. Nothing is enlarged.
        var scale = Math.Min(1, Math.Min(area.Width / image.Size.Width, area.Height / image.Size.Height));
        var size = image.Size * scale;
        var shown = new Rect(
            area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2, size.Width, size.Height);
        context.DrawImage(image, shown);
        Ui.DrawSymbol(context, item.Symbol, shown);
    }

    private void DrawLine(DrawingContext context, string text, Rect area, IBrush brush, bool right = false)
    {
        if (text.Length == 0 || area.Width < 8)
            return;
        var layout = Text(text, area.Width, 1, brush, right: right);
        layout.Draw(context, new Point(area.X, area.Y + (area.Height - layout.Height) / 2));
    }

    private TextLayout Text(string text, double width, int lines, IBrush brush, bool center = false, bool right = false)
    {
        var key = new TextKey(text, Math.Max(1, width), lines, brush, center, right);
        if (!_texts.TryGetValue(key, out var layout))
        {
            _texts[key] = layout = new TextLayout(
                text, Font, TextSize, brush,
                center ? TextAlignment.Center : right ? TextAlignment.Right : TextAlignment.Left,
                lines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap,
                TextTrimming.CharacterEllipsis,
                maxWidth: key.Width, maxLines: lines);
        }

        return layout;
    }

    private void ClearTexts()
    {
        foreach (var text in _texts.Values)
            text.Dispose();
        _texts.Clear();
    }

    /// <summary>The width a column needs to show every item completely.</summary>
    public double FitColumn(SortColumn column)
    {
        var extensions = _settings.Current.ShowExtensions;
        var texts = _shown.Select(item => column switch
        {
            SortColumn.Name => ItemText.Name(item, extensions, _typeNames.GetTypeName),
            SortColumn.Modified => ItemText.Date(item.Modified),
            SortColumn.Type => _typeNames.GetTypeName(item),
            _ => item is DriveItem drive ? DriveSpace(drive) : ItemText.SizeInKilobytes(item),
        });

        // Measuring is slow, and only a few of the longest texts can be the widest one.
        var widest = texts.Append(DetailsColumns.Title(column)).Distinct()
            .OrderByDescending(t => t.Length).Take(100)
            .Max(t =>
            {
                using var layout = new TextLayout(t, Font, TextSize, Brushes.Black);
                return layout.WidthIncludingTrailingWhitespace;
            });
        return Math.Ceiling(widest) + (column == SortColumn.Name ? 40 : 16);
    }

    // Pointer

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_tab is null || Selection is not { } selection)
            return;

        FinishRename();
        Focus();
        var properties = e.GetCurrentPoint(this).Properties;
        _pressed = _pointer = e.GetPosition(this);
        var index = Layout.HitTest(_pressed + Offset);
        var control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (properties.IsMiddleButtonPressed)
        {
            if (index >= 0 && _shown[index].IsFolder)
                OpenInNewTabRequested?.Invoke(_shown[index]);
        }
        else if (properties.IsRightButtonPressed)
        {
            if (index < 0)
                selection.Clear();
            else if (!selection.IsSelected(_shown[index]))
                selection.SelectOnly(index);
        }
        else if (properties.IsLeftButtonPressed)
        {
            if (e.ClickCount == 2 && index >= 0 && !control && !shift)
            {
                _action = PointerAction.None;
                OpenRequested?.Invoke();
            }
            else
            {
                PressLeft(selection, index, control, shift);
            }
        }
        else
        {
            return;
        }

        e.Handled = true;
    }

    private void PressLeft(SelectionModel selection, int index, bool control, bool shift)
    {
        if (index < 0)
        {
            if (!control)
                selection.Clear();
            StartRectangle(selection, control);
            return;
        }

        if (shift)
        {
            selection.SelectRange(index, keep: control);
            _action = PointerAction.Item;
        }
        else if (control)
        {
            selection.Toggle(index);
            _action = selection.IsSelected(_shown[index]) ? PointerAction.Item : PointerAction.None;
        }
        else if (selection.IsSelected(_shown[index]))
        {
            // Selecting only this item has to wait, because the user may want to drag all of them.
            _action = PointerAction.SelectedItem;
        }
        else
        {
            selection.SelectOnly(index);
            if (IsOnContent(_pressed))
                _action = PointerAction.Item;
            else
                StartRectangle(selection, keep: false);
        }
    }

    /// <summary>In the details view, a drag that starts beside the name draws a rectangle.</summary>
    private bool IsOnContent(Point point)
    {
        if (Layout is not DetailsLayout)
            return true;
        var x = -_sideOffset;
        foreach (var column in DetailsColumns.Of(View))
        {
            if (column.Column == SortColumn.Name)
                return point.X >= x && point.X < x + column.Width;
            x += column.Width;
        }

        return false;
    }

    private void StartRectangle(SelectionModel selection, bool keep)
    {
        _action = PointerAction.Rectangle;
        _beforeRectangle = keep ? [.. selection.SelectedNames] : [];
        _pressed += Offset;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_tab is null)
            return;
        _pointer = e.GetPosition(this);

        if (_action == PointerAction.Rectangle)
        {
            MoveRectangle();
            return;
        }

        if (_action is PointerAction.Item or PointerAction.SelectedItem)
        {
            var distance = _pointer - _pressed;
            if (Math.Abs(distance.X) >= DragDistance || Math.Abs(distance.Y) >= DragDistance)
            {
                _action = PointerAction.None;
                e.Pointer.Capture(null);
                DragRequested?.Invoke();
            }

            return;
        }

        SetHovered(Layout.HitTest(_pointer + Offset));
    }

    private void MoveRectangle()
    {
        var end = _pointer + Offset;
        var area = new Rect(_pressed, end).Normalize();
        if (_rectangle is null && area.Width < DragDistance && area.Height < DragDistance)
            return;

        _rectangle = area;
        Selection!.SelectRectangle(Layout.Intersecting(area), _beforeRectangle);

        if (_autoScroll is null)
        {
            _autoScroll = new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Input, (_, _) => AutoScroll());
            _autoScroll.Start();
        }

        InvalidateVisual();
    }

    /// <summary>Scrolls while the rectangle is drawn beyond the edge.</summary>
    private void AutoScroll()
    {
        var sideways = Layout.ScrollsHorizontally;
        var (position, size) = sideways ? (_pointer.X, Bounds.Width) : (_pointer.Y, Bounds.Height);
        var beyond = position < 0 ? position : position > size ? position - size : 0;
        if (beyond == 0)
            return;
        var step = Math.Clamp(beyond, -60, 60);
        Offset += sideways ? new Vector(step, 0) : new Vector(0, step);
        MoveRectangle();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_tab is null || Selection is not { } selection)
            return;

        var index = Layout.HitTest(e.GetPosition(this) + Offset);
        if (e.InitialPressMouseButton == MouseButton.Right)
        {
            MenuRequested?.Invoke(selection.Count == 0, e.KeyModifiers, null);
            e.Handled = true;
        }
        else if (_action == PointerAction.SelectedItem && index >= 0)
        {
            selection.SelectOnly(index);
        }

        EndPointerAction();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndPointerAction();
    }

    private void EndPointerAction()
    {
        _action = PointerAction.None;
        _autoScroll?.Stop();
        _autoScroll = null;
        if (_rectangle is null)
            return;
        _rectangle = null;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SetHovered(-1);
    }

    private void SetHovered(int index)
    {
        if (index == _hovered)
            return;
        _hovered = index;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (e.Delta.Y != 0)
                ZoomRequested?.Invoke(Math.Sign(e.Delta.Y));
        }
        else
        {
            var layout = Layout;
            var step = -e.Delta.Y * layout.ScrollStep;
            Offset += layout.ScrollsHorizontally ? new Vector(step, 0) : new Vector(-e.Delta.X * 48, step);
        }

        e.Handled = true;
    }

    /// <summary>Marks the folder that dragged files would be dropped into, and returns it.</summary>
    public FolderItem? SetDropPosition(Point? position)
    {
        var index = position is { } point ? Layout.HitTest(point + Offset) : -1;
        if (index >= 0 && !_shown[index].IsFolder)
            index = -1;
        if (index != _dropTarget)
        {
            _dropTarget = index;
            InvalidateVisual();
        }

        return index < 0 ? null : _shown[index];
    }

    // Keyboard

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e is { Handled: false, Key: Key.F10, KeyModifiers: KeyModifiers.Shift } && !IsRenaming)
        {
            RequestMenuAtFocus(KeyModifiers.None);
            e.Handled = true;
        }

        if (e.Handled || Selection is not { } selection || _shown.Count == 0 || IsRenaming)
            return;
        if ((e.KeyModifiers & (KeyModifiers.Alt | KeyModifiers.Meta)) != 0)
            return;

        var control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var focused = selection.FocusedIndex;

        // A space continues a name that is being typed.
        if (e.Key == Key.Space && !IsTyping)
        {
            if (focused >= 0)
            {
                if (control)
                    selection.Toggle(focused);
                else
                    selection.SelectOnly(focused);
                e.Handled = true;
            }

            return;
        }

        int target;
        switch (e.Key)
        {
            case Key.Home:
                target = 0;
                break;
            case Key.End:
                target = _shown.Count - 1;
                break;
            case Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Left or Key.Right:
                target = focused < 0 ? 0 : Layout.Move(focused, e.Key);
                break;
            default:
                return;
        }

        if (shift)
            selection.SelectRange(target, keep: control);
        else if (control)
            selection.Focus(target);
        else
            selection.SelectOnly(target);
        ScrollIntoView(target);
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);

        // When the key is released, as in Explorer. Otherwise the open menu would receive the rest of the key press.
        if (e.Handled || e.Key != Key.Apps || IsRenaming)
            return;
        RequestMenuAtFocus(e.KeyModifiers);
        e.Handled = true;
    }

    private void RequestMenuAtFocus(KeyModifiers modifiers)
    {
        if (Selection is not { } selection)
            return;
        var at = new Point(16, 16);
        if (selection.Count > 0)
        {
            var index = selection.FocusedIndex is >= 0 and var focused ? focused : selection.IndexOf(selection.SelectedNames[0]);
            ScrollIntoView(index);
            var bounds = BoundsOf(index);
            at = new Point(bounds.X + Math.Min(40, bounds.Width / 2), bounds.Center.Y);
        }

        MenuRequested?.Invoke(selection.Count == 0, modifiers, at);
    }

    private bool IsTyping => _typed.Length > 0 && Environment.TickCount64 - _lastTyped < TypingPause.TotalMilliseconds;

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Handled || IsRenaming || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]) || Selection is not { } selection)
            return;

        var continues = IsTyping;
        _typed = continues ? _typed + e.Text : e.Text;
        _lastTyped = Environment.TickCount64;

        // The same letter again goes to the next item that starts with it.
        var repeated = _typed.Length > 1 && _typed.All(c => c == _typed[0]);
        var index = selection.FindByPrefix(repeated ? _typed[..1] : _typed, stay: continues && !repeated);
        if (index >= 0)
        {
            selection.SelectOnly(index);
            ScrollIntoView(index);
        }

        e.Handled = true;
    }

    // Renaming

    /// <summary>Makes the name of an item editable. Nothing happens if the name is not changed.</summary>
    public void BeginRename(FolderItem item, Action<string> rename)
    {
        CancelRename();
        var index = Selection?.IndexOf(item.Name) ?? -1;
        if (index < 0)
            return;
        ScrollIntoView(index);

        _editing = item.Name;
        _finishEditing = rename;
        _editor = new TextBox
        {
            Text = item.Name,
            FontFamily = Font.FontFamily,
            FontSize = TextSize,
            Padding = new Thickness(3, 2),
            MinHeight = 0,
            MinWidth = 0,
            AcceptsReturn = false,
            VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
        };
        AutomationProperties.SetName(_editor, "Name");
        _editor.KeyDown += OnEditorKeyDown;
        _editor.LostFocus += OnEditorLostFocus;
        LogicalChildren.Add(_editor);
        VisualChildren.Add(_editor);
        InvalidateMeasure();
        InvalidateVisual();

        _editor.Focus();
        var extension = item.IsFolder ? 0 : Path.GetExtension(item.Name).Length;
        _editor.SelectionStart = 0;
        _editor.SelectionEnd = extension == item.Name.Length ? extension : item.Name.Length - extension;
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            FinishRename();
        else if (e.Key == Key.Escape)
            CancelRename();
        else
            return;
        e.Handled = true;
        Focus();
    }

    private void OnEditorLostFocus(object? sender, RoutedEventArgs e) => FinishRename();

    private void FinishRename()
    {
        if (_editor is null)
            return;
        var (name, old, finish) = (_editor.Text?.Trim() ?? "", _editing!, _finishEditing!);
        CancelRename();
        if (name.Length > 0 && name != old)
            finish(name);
    }

    public void CancelRename()
    {
        if (_editor is not { } editor)
            return;

        // Removing the text box takes its focus away, which must not count as finishing.
        _editor = null;
        _editing = null;
        _finishEditing = null;
        editor.KeyDown -= OnEditorKeyDown;
        editor.LostFocus -= OnEditorLostFocus;
        VisualChildren.Remove(editor);
        LogicalChildren.Remove(editor);
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _editor?.Measure(availableSize);
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_editor is not null && Selection?.IndexOf(_editing!) is >= 0 and var index)
            _editor.Arrange(EditorArea(BoundsOf(index), finalSize));
        return finalSize;
    }

    private Rect EditorArea(Rect bounds, Size size)
    {
        var layout = Layout;
        if (layout is GridLayout { IsTile: false })
            return new Rect(bounds.X, bounds.Y + layout.IconSize + 6, bounds.Width, 28);
        if (layout is not DetailsLayout)
            return new Rect(bounds.X + layout.IconSize + 10, bounds.Y + (bounds.Height - 26) / 2, bounds.Width - layout.IconSize - 10, 26);

        var x = bounds.X;
        foreach (var column in DetailsColumns.Of(View))
        {
            if (column.Column == SortColumn.Name)
                return new Rect(x + 28, bounds.Y + 1, Math.Min(column.Width - 30, size.Width - x - 28), bounds.Height - 2);
            x += column.Width;
        }

        return default;
    }

    // Accessibility

    protected override AutomationPeer OnCreateAutomationPeer() => new FileListAutomationPeer(this);

    internal IReadOnlyList<FolderItem> ShownItems => _shown;

    internal IEnumerable<int> VisibleIndexes =>
        Layout.Intersecting(new Rect(Offset.X, Offset.Y, Bounds.Width, Bounds.Height));

    internal string NameOf(FolderItem item) =>
        ItemText.Name(item, _settings.Current.ShowExtensions, _typeNames.GetTypeName);
}
