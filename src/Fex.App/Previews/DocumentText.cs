using System.Text;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Utilities;
using Fex.App.Appearance;
using Fex.Previews;

namespace Fex.App.Previews;

/// <summary>
/// A paragraph with formatted parts and links. The links are no controls, because those would break wrapping and selection.
/// </summary>
public sealed class DocumentText : SelectableTextBlock
{
    private readonly List<(int Start, int Length, RunStyle Style, string? Link)> _parts = [];
    private readonly List<(int Start, int Length, string Address)> _links = [];
    private int _focusedLink = -1, _pressedLink = -1;

    public DocumentText(IEnumerable<DocumentRun> runs, double size = 13, FontWeight weight = FontWeight.Normal)
    {
        var text = new StringBuilder();
        foreach (var run in runs)
        {
            if (run.Text.Length == 0)
                continue;
            _parts.Add((text.Length, run.Text.Length, run.Style, run.Link));
            if (run.Link is { } address)
            {
                // A link can have parts with different formats.
                if (_links.Count > 0 && _links[^1] is var last && last.Address == address && last.Start + last.Length == text.Length)
                    _links[^1] = last with { Length = last.Length + run.Text.Length };
                else
                    _links.Add((text.Length, run.Text.Length, address));
            }

            text.Append(run.Text);
        }

        Text = text.ToString();
        FontSize = size;
        FontWeight = weight;
        TextWrapping = TextWrapping.Wrap;
        IsTabStop = _links.Count > 0;
        this.Themed(ForegroundProperty, "Text").Themed(SelectionBrushProperty, "Selected");
    }

    /// <summary>With the address as it is in the file.</summary>
    public event Action<string>? LinkActivated;

    internal IReadOnlyList<(int Start, int Length, string Address)> Links => _links;

    internal int FocusedLink => _focusedLink;

    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    // Drawing

    protected override TextLayout CreateTextLayout(string? text)
    {
        var palette = Palette.Current;
        var size = Math.Max(1, FontSize);
        var spans = new List<ValueSpan<TextRunProperties>>();
        var (from, to) = (Math.Min(SelectionStart, SelectionEnd), Math.Max(SelectionStart, SelectionEnd));
        foreach (var (start, length, style, link) in _parts)
        {
            // The text color of contrast themes may be invisible on their selection.
            if (palette.IsContrast && from < start + length && to > start)
            {
                var (first, last) = (Math.Max(from, start), Math.Min(to, start + length));
                Add(start, first - start, style, link, false);
                Add(first, last - first, style, link, true);
                Add(last, start + length - last, style, link, false);
            }
            else
            {
                Add(start, length, style, link, false);
            }
        }

        return new TextLayout(
            text, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch), size, Foreground, TextAlignment, TextWrapping, TextTrimming, null,
            FlowDirection, _constraint.Width, double.PositiveInfinity, textStyleOverrides: spans);

        void Add(int start, int length, RunStyle style, string? link, bool isSelected)
        {
            if (length <= 0)
                return;
            var isCode = style.HasFlag(RunStyle.Code);
            var typeface = new Typeface(
                isCode ? CodeView.Font : FontFamily, style.HasFlag(RunStyle.Italic) || style.HasFlag(RunStyle.MissingPicture) ? FontStyle.Italic : FontStyle,
                style.HasFlag(RunStyle.Bold) && FontWeight < FontWeight.Bold ? FontWeight.Bold : FontWeight);
            var decorations = new TextDecorationCollection();
            if (link is not null)
                decorations.AddRange(Avalonia.Media.TextDecorations.Underline);
            if (style.HasFlag(RunStyle.Strikethrough))
                decorations.AddRange(Avalonia.Media.TextDecorations.Strikethrough);
            spans.Add(new ValueSpan<TextRunProperties>(start, length, new GenericTextRunProperties(
                typeface, isCode ? size * 0.92 : size, decorations.Count > 0 ? decorations : null,
                isSelected ? palette.SelectedText : link is not null ? palette.Link : style.HasFlag(RunStyle.MissingPicture) ? palette.SecondaryText : Foreground,
                isCode && !palette.IsContrast ? palette.Hover : null)));
        }
    }

    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
        base.RenderTextLayout(context, origin);
        if (!IsFocused || _focusedLink < 0)
            return;
        var pen = new Pen(Palette.Current.Text);
        foreach (var area in AreasOf(_focusedLink))
            context.DrawRectangle(null, pen, new RoundedRect(area.Translate(origin - new Point(Padding.Left, Padding.Top)).Inflate(1), 2));
    }

    /// <summary>One for each line the link is in.</summary>
    internal IEnumerable<Rect> AreasOf(int link) =>
        TextLayout.HitTestTextRange(_links[link].Start, _links[link].Length).Select(r => r.Translate(new Vector(Padding.Left, Padding.Top)));

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Palette.Current.Changed += OnColorsChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Palette.Current.Changed -= OnColorsChanged;
    }

    private void OnColorsChanged()
    {
        InvalidateTextLayout();
        InvalidateVisual();
    }

    // Links

    private int LinkAt(Point point) => _links.Count == 0 ? -1 : Enumerable.Range(0, _links.Count).FirstOrDefault(i => AreasOf(i).Any(a => a.Contains(point)), -1);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var link = LinkAt(e.GetPosition(this));
        Cursor = link < 0 ? null : LinkCursor;
        ToolTip.SetTip(this, link < 0 ? null : DocumentLink.Describe(_links[link].Address));
    }

    private static readonly Cursor LinkCursor = new(StandardCursorType.Hand);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _pressedLink = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ? LinkAt(e.GetPosition(this)) : -1;
        if (_pressedLink >= 0)
            _focusedLink = _pressedLink;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var pressed = _pressedLink;
        _pressedLink = -1;

        // Moving over a link with the button pressed selects its text.
        if (pressed >= 0 && e.InitialPressMouseButton == MouseButton.Left && SelectionStart == SelectionEnd && LinkAt(e.GetPosition(this)) == pressed)
            Activate(pressed);
    }

    internal void Activate(int link) => LinkActivated?.Invoke(_links[link].Address);

    internal void FocusLink(int link)
    {
        _focusedLink = link;
        if (!IsFocused)
            Focus();
        _focusedLink = link;
        this.BringIntoView(AreasOf(link).FirstOrDefault().Inflate(4));
        InvalidateVisual();
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        if (_links.Count > 0 && e.NavigationMethod == NavigationMethod.Tab)
            FocusLink(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? _links.Count - 1 : 0);
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _focusedLink = -1;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space && e.KeyModifiers == KeyModifiers.None && _focusedLink >= 0)
        {
            Activate(_focusedLink);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Tab && (e.KeyModifiers & ~KeyModifiers.Shift) == 0 && _links.Count > 0)
        {
            var next = _focusedLink + (e.KeyModifiers == KeyModifiers.Shift ? -1 : 1);
            if (next >= 0 && next < _links.Count)
            {
                FocusLink(next);
                e.Handled = true;
                return;
            }
        }

        base.OnKeyDown(e);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(DocumentText owner) : ControlAutomationPeer(owner)
    {
        private IReadOnlyList<LinkPeer>? _peers;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string? GetNameCore() => owner.Text;

        protected override IReadOnlyList<AutomationPeer> GetChildrenCore() =>
            _peers ??= [.. Enumerable.Range(0, owner._links.Count).Select(i => new LinkPeer(this, owner, i))];

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;
    }

    private sealed class LinkPeer(Peer parent, DocumentText text, int index) : ControlAutomationPeer(text), IInvokeProvider
    {
        public void Invoke() => text.Activate(index);

        protected override string? GetNameCore() => text.Text?.Substring(text._links[index].Start, text._links[index].Length);
        protected override string? GetHelpTextCore() => DocumentLink.Describe(text._links[index].Address);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Hyperlink;
        protected override string GetClassNameCore() => "Link";
        protected override string? GetAutomationIdCore() => null;
        protected override string? GetAcceleratorKeyCore() => null;
        protected override string? GetAccessKeyCore() => null;
        protected override AutomationPeer? GetLabeledByCore() => null;
        protected override AutomationPeer GetParentCore() => parent;
        protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore() => [];
        protected override bool IsContentElementCore() => true;
        protected override bool IsControlElementCore() => true;
        protected override bool IsEnabledCore() => true;
        protected override bool IsKeyboardFocusableCore() => true;
        protected override bool HasKeyboardFocusCore() => text.IsFocused && text._focusedLink == index;

        protected override Rect GetBoundingRectangleCore() =>
            TopLevel.GetTopLevel(text) is { } root && text.TransformToVisual(root) is { } matrix
                ? text.AreasOf(index).FirstOrDefault().TransformToAABB(matrix)
                : default;

        protected override void BringIntoViewCore() => text.BringIntoView(text.AreasOf(index).FirstOrDefault());
        protected override void SetFocusCore() => text.FocusLink(index);
        protected override bool ShowContextMenuCore() => false;
        protected override bool TrySetParent(AutomationPeer? parent) => false;
    }
}
