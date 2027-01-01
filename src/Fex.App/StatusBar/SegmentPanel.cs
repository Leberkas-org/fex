using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Fex.Core.StatusBar;

namespace Fex.App.StatusBar;

/// <summary>
/// Arranges the segments on both sides. Leaves some out if there is no space. For the keyboard, all of them are one stop.
/// </summary>
internal sealed class SegmentPanel : Panel
{
    /// <summary>What matters least goes first.</summary>
    private static readonly SegmentKind[] Dropped = [SegmentKind.FreeSpace, SegmentKind.Selection, SegmentKind.Operation, SegmentKind.Sync, SegmentKind.Sessions];

    private static readonly SegmentKind[] Shortened = [SegmentKind.Branch, SegmentKind.Progress, SegmentKind.Items];

    /// <summary>The least space between the sides.</summary>
    private const double Gap = 8;

    public SegmentPanel()
    {
        Children.AddRange(Enum.GetValues<SegmentKind>().Select(k => new SegmentButton(k)));
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Once);
    }

    public IEnumerable<SegmentButton> Segments => Children.Cast<SegmentButton>();

    public SegmentButton this[SegmentKind kind] => (SegmentButton)Children[(int)kind];

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
            child.Measure(availableSize);
        InvalidateArrange();
        return new Size(0, SegmentButton.BarHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var shown = Segments.Where(s => s.Segment is not null).ToList();
        var overlap = shown.Count > 0 ? SegmentButton.OverlapOf(shown[0].Look) : 0;
        var widths = Widths();
        foreach (var kind in Dropped)
        {
            if (Excess() <= 0)
                break;
            shown.RemoveAll(s => s.Kind == kind);
            widths = Widths();
        }

        foreach (var kind in Shortened)
        {
            if (Excess() > 0 && shown.Find(s => s.Kind == kind) is { } segment)
                widths[segment] = Math.Max(segment.LeastWidthFor(IsEdge(segment)), widths[segment] - Excess());
        }

        foreach (var segment in Segments.Except(shown))
        {
            segment.Place(false, false);
            segment.Arrange(default);
        }

        var x = 0.0;
        foreach (var segment in shown.Where(s => s.IsLeft))
        {
            Arrange(segment, x);
            x += widths[segment] - overlap;
        }

        x = finalSize.Width;
        foreach (var segment in shown.Where(s => !s.IsLeft).Reverse())
        {
            Arrange(segment, x - widths[segment]);
            x -= widths[segment] - overlap;
        }

        return finalSize;

        bool IsEdge(SegmentButton segment) => segment == shown[0] || (segment == shown[^1] && !segment.IsLeft);

        Dictionary<SegmentButton, double> Widths() => shown.ToDictionary(s => s, s => s.WidthFor(IsEdge(s)));

        double Excess() => widths.Values.Sum() - overlap * Math.Max(0, shown.Count - 2) + Gap - finalSize.Width;

        void Arrange(SegmentButton segment, double left)
        {
            segment.Place(true, IsEdge(segment));
            segment.Arrange(new Rect(left, 0, widths[segment], finalSize.Height));
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Left or Key.Right or Key.Home or Key.End))
            return;
        var all = Segments.Where(s => s.Focusable && s.IsVisible).ToList();
        if (all.Count == 0)
            return;
        var index = all.FindIndex(s => s.IsFocused);
        index = e.Key switch
        {
            Key.Home => 0,
            Key.End => all.Count - 1,
            Key.Left => Math.Max(0, index - 1),
            _ => Math.Min(all.Count - 1, index + 1),
        };
        all[index].Focus(NavigationMethod.Directional);
        e.Handled = true;
    }
}
