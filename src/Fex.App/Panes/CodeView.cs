using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Utilities;
using Fex.App.Services;
using Fex.Previews;

namespace Fex.App.Panes;

/// <summary>
/// Shows source code with colors. Laying out all of it at once would block the window noticeably, so this draws only the lines
/// that can be seen. It does not wrap lines and lies in a scroll viewer.
/// </summary>
public sealed class CodeView : Control
{
    public static readonly FontFamily Font = new("Cascadia Mono, Consolas");

    /// <summary>Longer lines go on in the next row, because a row is always laid out as a whole.</summary>
    internal const int MaxRowLength = 400;

    private const double Size = 12;
    private const int TabSize = 4;

    private readonly IReadOnlyList<CodeSpan> _spans;
    private readonly List<(int Start, int Length)> _rows = [];
    private readonly Dictionary<int, TextLayout> _layouts = [];
    private readonly Typeface _typeface = new(Font);
    private readonly Thickness _padding;
    private readonly double _rowHeight, _characterWidth;
    private double _width;
    private Rect _viewport;
    private int _anchor, _caret;
    private double _column = -1;

    /// <summary>What the last press has selected. Moving within a selected word changes nothing.</summary>
    private (int Start, int End)? _press;

    /// <param name="spans">From a plugin, so they may be anything. Those that make no sense are left out.</param>
    public CodeView(string text, IReadOnlyList<CodeSpan>? spans, Thickness padding)
    {
        Text = text;
        _spans = Valid(spans ?? [], text.Length);
        _padding = padding;
        Focusable = true;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Ibeam);
        using (var sample = new TextLayout("0", _typeface, Size, null))
            (_characterWidth, _rowHeight) = (sample.WidthIncludingTrailingWhitespace, Math.Ceiling(sample.Height));
        FindRows();
        EffectiveViewportChanged += (_, e) =>
        {
            if (_viewport == e.EffectiveViewport)
                return;
            _viewport = e.EffectiveViewport;
            InvalidateVisual();
        };

        var menu = new MenuFlyout();
        var copy = new MenuItem { Header = "Copy", InputGesture = new KeyGesture(Key.C, KeyModifiers.Control) };
        copy.Click += (_, _) => Copy();
        var all = new MenuItem { Header = "Select all", InputGesture = new KeyGesture(Key.A, KeyModifiers.Control) };
        all.Click += (_, _) => SelectAll();
        menu.Items.Add(copy);
        menu.Items.Add(all);
        menu.Opening += (_, _) => copy.IsEnabled = SelectedText.Length > 0;
        ContextFlyout = menu;
    }

    public string Text { get; }

    public string SelectedText => Text[Math.Min(_anchor, _caret)..Math.Max(_anchor, _caret)];

    internal int RowCount => _rows.Count;

    /// <summary>How many rows are laid out at the moment.</summary>
    internal int LaidOut => _layouts.Count;

    internal IReadOnlyList<CodeSpan> Spans => _spans;

    private static List<CodeSpan> Valid(IReadOnlyList<CodeSpan> spans, int length)
    {
        var valid = new List<CodeSpan>(spans.Count);
        var at = 0;
        foreach (var span in spans)
        {
            if (span.Start < at || span.Length <= 0 || span.Length > length - span.Start)
                continue;
            valid.Add(span);
            at = span.Start + span.Length;
        }

        return valid;
    }

    private void FindRows()
    {
        var most = 0;
        for (var start = 0; start <= Text.Length;)
        {
            var end = Text.IndexOf('\n', start);
            var next = end < 0 ? Text.Length + 1 : end + 1;
            end = end < 0 ? Text.Length : end;
            if (end > start && Text[end - 1] == '\r')
                end--;
            while (end - start > MaxRowLength)
            {
                var length = char.IsHighSurrogate(Text[start + MaxRowLength - 1]) ? MaxRowLength - 1 : MaxRowLength;
                Add(start, length);
                start += length;
            }

            Add(start, end - start);
            start = next;
        }

        _width = most * _characterWidth;

        void Add(int start, int length)
        {
            _rows.Add((start, length));
            var columns = 0;
            foreach (var c in Text.AsSpan(start, length))
                columns += c == '\t' ? TabSize - columns % TabSize : c >= 0x1100 ? 2 : 1;
            most = Math.Max(most, columns);
        }
    }

    // Layout

    protected override Size MeasureOverride(Size availableSize) => new(
        Math.Ceiling(_width) + _padding.Left + _padding.Right, _rows.Count * _rowHeight + _padding.Top + _padding.Bottom);

    private double Top(int row) => _padding.Top + row * _rowHeight;

    private int RowAt(double y) => Math.Clamp((int)Math.Floor((y - _padding.Top) / _rowHeight), 0, _rows.Count - 1);

    private (int First, int Last) VisibleRows => (RowAt(_viewport.Top), RowAt(_viewport.Bottom));

    private TextLayout LayoutOf(int row)
    {
        if (_layouts.TryGetValue(row, out var layout))
            return layout;
        var (start, length) = _rows[row];
        return _layouts[row] = Create(row, Palette.Current.Text, ColorsOf(start, length));
    }

    private TextLayout Create(int row, IBrush brush, IReadOnlyList<ValueSpan<TextRunProperties>>? colors)
    {
        var (start, length) = _rows[row];

        // The library ends lines at more characters than this view does.
        var text = Text.Substring(start, length).Replace('\r', ' ').Replace('\u2028', ' ').Replace('\u2029', ' ').Replace('\v', ' ').Replace('\f', ' ').Replace('\u0085', ' ');
        return new TextLayout(text, _typeface, Size, brush, textStyleOverrides: colors);
    }

    private List<ValueSpan<TextRunProperties>> ColorsOf(int start, int length)
    {
        // The first span that ends in this row or later.
        int low = 0, high = _spans.Count;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (_spans[middle].Start + _spans[middle].Length <= start)
                low = middle + 1;
            else
                high = middle;
        }

        var colors = new List<ValueSpan<TextRunProperties>>();
        for (; low < _spans.Count && _spans[low].Start < start + length; low++)
        {
            var from = Math.Max(_spans[low].Start, start);
            var to = Math.Min(_spans[low].Start + _spans[low].Length, start + length);
            colors.Add(new ValueSpan<TextRunProperties>(from - start, to - from, new GenericTextRunProperties(
                _typeface, Size, foregroundBrush: Palette.Current.CodeBrush(_spans[low].Style))));
        }

        return colors;
    }

    private void ForgetLayouts()
    {
        foreach (var layout in _layouts.Values)
            layout.Dispose();
        _layouts.Clear();
    }

    public override void Render(DrawingContext context)
    {
        var palette = Palette.Current;

        // Something has to be there for the pointer.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (_viewport.Width <= 0 || _viewport.Height <= 0)
            return;
        var (first, last) = VisibleRows;
        foreach (var row in _layouts.Keys.Where(r => r < first - 50 || r > last + 50).ToList())
        {
            _layouts.Remove(row, out var layout);
            layout!.Dispose();
        }

        var (from, to) = (Math.Min(_anchor, _caret), Math.Max(_anchor, _caret));
        for (var row = first; row <= last; row++)
        {
            var (start, length) = _rows[row];
            var origin = new Point(_padding.Left, Top(row));
            var layout = LayoutOf(row);
            var areas = from < to && from <= start + length && to > start ? SelectedAreas(layout, row, from, to) : [];
            foreach (var area in areas)
                context.FillRectangle(palette.Selected, area);
            layout.Draw(context, origin);
            if (!palette.IsContrast)
                continue;

            // The text color of these themes may be invisible on their selection.
            foreach (var area in areas)
            {
                using (context.PushClip(area))
                using (var inverted = Create(row, palette.SelectedText, null))
                    inverted.Draw(context, origin);
            }
        }

        if (IsFocused && RowOf(_caret) is var at && at >= first && at <= last)
        {
            var x = Math.Round(X(at, _caret)) + 0.5;
            context.DrawLine(new Pen(palette.Text), new Point(x, Top(at)), new Point(x, Top(at) + _rowHeight));
        }
    }

    private List<Rect> SelectedAreas(TextLayout layout, int row, int from, int to)
    {
        var (start, length) = _rows[row];
        var origin = new Vector(_padding.Left, Top(row));
        var (first, last) = (Math.Max(from, start) - start, Math.Min(to, start + length) - start);
        var areas = first < last
            ? layout.HitTestTextRange(first, last - first).Select(r => new Rect(r.X, 0, r.Width, _rowHeight).Translate(origin)).ToList()
            : [];

        // A selected line end is visible, too.
        if (to > start + length && row + 1 < _rows.Count && _rows[row + 1].Start > start + length)
            areas.Add(new Rect(X(row, start + length), Top(row), _characterWidth / 2, _rowHeight));
        return areas;
    }

    // Positions

    private int RowOf(int position)
    {
        int low = 0, high = _rows.Count - 1;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (_rows[middle].Start <= position)
                low = middle;
            else
                high = middle - 1;
        }

        return low;
    }

    private double X(int row, int position)
    {
        var (start, length) = _rows[row];
        return _padding.Left + LayoutOf(row).HitTestTextPosition(Math.Clamp(position - start, 0, length)).X;
    }

    internal int PositionAt(Point point)
    {
        var row = RowAt(point.Y);
        var (start, length) = _rows[row];
        var hit = LayoutOf(row).HitTestPoint(new Point(Math.Max(0, point.X - _padding.Left), 1));
        return start + Math.Clamp(hit.TextPosition, 0, length);
    }

    internal Point PointAt(int position)
    {
        var row = RowOf(position);
        return new Point(X(row, position), Top(row) + _rowHeight / 2);
    }

    // Selection

    public void SelectAll()
    {
        (_anchor, _caret) = (0, Text.Length);
        InvalidateVisual();
    }

    public void Copy()
    {
        if (SelectedText is { Length: > 0 } text)
            _ = TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(text);
    }

    private void Select(int anchor, int caret, bool keepColumn = false)
    {
        (_anchor, _caret) = (anchor, caret);
        if (!keepColumn)
            _column = -1;
        var row = RowOf(caret);
        this.BringIntoView(new Rect(X(row, caret) - 8, Top(row), 16, _rowHeight));
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this);
        if (point.Properties.IsRightButtonPressed)
            Focus();
        if (!point.Properties.IsLeftButtonPressed)
            return;
        Focus();
        var at = PositionAt(point.Position);
        var (start, length) = _rows[RowOf(at)];
        switch (e.ClickCount)
        {
            case 1:
                Select(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? _anchor : at, at);
                break;
            case 2:
                Select(WordStart(at), WordEnd(at));
                break;
            default:
                Select(start, start + length);
                break;
        }

        _press = (Math.Min(_anchor, _caret), Math.Max(_anchor, _caret));
        if (e.ClickCount == 1)
            _press = (_anchor, _anchor);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer.Captured == this && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            && PositionAt(e.GetPosition(this)) is var at && at != _caret && _press is { } press
            && (at < press.Start || at > press.End || press.Start == press.End))
            Select(at < press.Start ? press.End : press.Start, at);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        e.Pointer.Capture(null);
    }

    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_' || char.IsSurrogate(c);

    private int WordStart(int at)
    {
        while (at > 0 && IsWord(Text[at - 1]))
            at--;
        return at;
    }

    private int WordEnd(int at)
    {
        while (at < Text.Length && IsWord(Text[at]))
            at++;
        return at;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
            return;
        var isControl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if ((e.KeyModifiers & ~(KeyModifiers.Control | KeyModifiers.Shift)) != 0)
            return;
        switch (e.Key)
        {
            case Key.A when isControl:
                SelectAll();
                break;
            case Key.C or Key.Insert when isControl:
                Copy();
                break;
            default:
                if (Moved(e.Key, isControl) is not { } to)
                    return;
                Select(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? _anchor : to, to, keepColumn: e.Key is Key.Up or Key.Down or Key.PageUp or Key.PageDown);
                break;
        }

        e.Handled = true;
    }

    private int? Moved(Key key, bool isControl)
    {
        var row = RowOf(_caret);
        var (start, length) = _rows[row];
        var page = Math.Max(1, (int)(_viewport.Height / _rowHeight) - 1);
        switch (key)
        {
            case Key.Left when isControl:
                var left = _caret;
                while (left > 0 && !IsWord(Text[left - 1]))
                    left--;
                return WordStart(left);
            case Key.Right when isControl:
                var right = WordEnd(_caret);
                while (right < Text.Length && !IsWord(Text[right]))
                    right++;
                return right;
            case Key.Left:
                return _caret > start ? _caret - (_caret - start > 1 && char.IsLowSurrogate(Text[_caret - 1]) ? 2 : 1)
                    : row > 0 ? _rows[row - 1].Start + _rows[row - 1].Length : 0;
            case Key.Right:
                return _caret < start + length ? _caret + (_caret + 1 < start + length && char.IsHighSurrogate(Text[_caret]) ? 2 : 1)
                    : row + 1 < _rows.Count ? _rows[row + 1].Start : _caret;
            case Key.Home:
                return isControl ? 0 : start;
            case Key.End:
                return isControl ? Text.Length : start + length;
            case Key.Up:
                return Vertical(row - 1);
            case Key.Down:
                return Vertical(row + 1);
            case Key.PageUp:
                return Vertical(Math.Max(0, row - page));
            case Key.PageDown:
                return Vertical(Math.Min(_rows.Count - 1, row + page));
            default:
                return null;
        }

        int Vertical(int target)
        {
            if (target < 0 || target >= _rows.Count)
                return _caret;
            if (_column < 0)
                _column = X(row, _caret);
            return PositionAt(new Point(_column, Top(target) + 1));
        }
    }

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

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Palette.Current.Changed += OnColorsChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Palette.Current.Changed -= OnColorsChanged;
        ForgetLayouts();
    }

    private void OnColorsChanged()
    {
        ForgetLayouts();
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>Screen readers get the whole text, not only what is drawn.</summary>
    private sealed class Peer(CodeView owner) : ControlAutomationPeer(owner), IValueProvider
    {
        public bool IsReadOnly => true;

        public string? Value => owner.Text;

        public void SetValue(string? value) => throw new InvalidOperationException("This text cannot be changed.");

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Document;

        protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : "Source code";

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;
    }
}
