using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Rendering;
using Fex.App.Appearance;
using Fex.App.Claude;
using Fex.Core.Claude;
using Fex.Core.StatusBar;

namespace Fex.App.StatusBar;

/// <summary>How the segments are drawn.</summary>
internal enum SegmentLook
{
    /// <summary>Filled arrows that lie in each other.</summary>
    Arrows,

    /// <summary>Colored text with thin arrows between.</summary>
    Plain,

    /// <summary>Boxes with borders, for contrast themes.</summary>
    Boxes,
}

/// <summary>One segment of the status bar. Draws itself, and has no template.</summary>
internal sealed class SegmentButton : Button, ICustomHitTest
{
    public const double BarHeight = 26;

    /// <summary>How far the tip of an arrow reaches out.</summary>
    private const double Depth = 9;

    private const double IconSize = 13, IconSpace = IconSize + 6;

    /// <summary>To this width, a text can be shortened if there is no space.</summary>
    private const double MinText = 60;

    private static readonly Geometry BranchIcon = Geometry.Parse(
        "M2.2,3 A1.8,1.8 0 1 1 5.8,3 A1.8,1.8 0 1 1 2.2,3 M2.2,13 A1.8,1.8 0 1 1 5.8,13 A1.8,1.8 0 1 1 2.2,13 "
        + "M10.2,5 A1.8,1.8 0 1 1 13.8,5 A1.8,1.8 0 1 1 10.2,5 M4,5 V11 M12,7 C12,10 4,8 4,11");

    private static readonly Geometry CommitIcon = Geometry.Parse("M5,8 A3,3 0 1 1 11,8 A3,3 0 1 1 5,8 M1,8 H5 M11,8 H15");
    private static readonly Geometry PenIcon = Geometry.Parse("M3,13 L4,10 L11,3 L13,5 L6,12 Z");
    private static readonly Geometry WarningIcon = Geometry.Parse("M8,2 L14.5,14 H1.5 Z M8,6.5 V10 M8,12 V12.1");
    private static readonly Geometry DiskIcon = Geometry.Parse("M3,5 H13 A1.5,1.5 0 0 1 14.5,6.5 V9.5 A1.5,1.5 0 0 1 13,11 H3 A1.5,1.5 0 0 1 1.5,9.5 V6.5 A1.5,1.5 0 0 1 3,5 M11.5,8 V8.1");

    private SegmentLook _look;
    private bool _isEdge;
    private Segment? _segment;

    public SegmentButton(SegmentKind kind)
    {
        Kind = kind;
        FontSize = 12;
        Height = BarHeight;
        FontWeight = kind is SegmentKind.Branch or SegmentKind.Operation or SegmentKind.Conflicts ? FontWeight.SemiBold : FontWeight.Normal;
        IsVisible = false;
    }

    protected override Type StyleKeyOverride => typeof(SegmentButton);

    public SegmentKind Kind { get; }

    public bool IsLeft => Kind is SegmentKind.Items or SegmentKind.Selection;

    public bool CanClick => _segment?.Hint is not null;

    /// <summary>There is space for it.</summary>
    public bool IsFitting { get; private set; }

    /// <summary>Null hides it.</summary>
    public Segment? Segment
    {
        get => _segment;
        set
        {
            if (_segment == value)
                return;
            _segment = value;
            IsVisible = value is not null;
            if (value is null)
                return;
            AutomationProperties.SetName(this, value.Name);
            AutomationProperties.SetHelpText(this, value.Hint);
            ToolTip.SetTip(this, value.Hint is null ? value.Name : $"{value.Name}\n{value.Hint}");
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public SegmentLook Look
    {
        get => _look;
        set
        {
            if (_look == value)
                return;
            _look = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>By how much neighbours lie over each other. One pixel less than the tip leaves a fine gap.</summary>
    public static double OverlapOf(SegmentLook look) => look switch
    {
        SegmentLook.Arrows => Depth - 1,
        SegmentLook.Boxes => 1,
        _ => 0,
    };

    private double IconWidth => IconOf(_segment!) is null ? 0 : IconSpace;

    /// <summary>Space on the side of the window's edge and on the other one.</summary>
    private (double Outer, double Inner) Paddings(bool isEdge) => _look == SegmentLook.Arrows
        ? (isEdge ? 14 : 19, 17)
        : (isEdge ? 14 : 10, 10);

    private double LongestText => Kind switch
    {
        SegmentKind.Branch => 210,
        SegmentKind.Items => 260,
        SegmentKind.Progress => 200,
        _ => double.PositiveInfinity,
    };

    public double WidthFor(bool isEdge)
    {
        var (outer, inner) = Paddings(isEdge);
        using var text = LayoutText(double.PositiveInfinity, null);
        return Math.Ceiling(outer + inner + IconWidth + Math.Min(text.WidthIncludingTrailingWhitespace, LongestText));
    }

    public double LeastWidthFor(bool isEdge)
    {
        var (outer, inner) = Paddings(isEdge);
        return Math.Min(WidthFor(isEdge), outer + inner + IconWidth + MinText);
    }

    /// <summary>Called when the place is known.</summary>
    public void Place(bool isFitting, bool isEdge)
    {
        IsFitting = isFitting;
        Focusable = isFitting && CanClick;
        if (_isEdge == isEdge)
            return;
        _isEdge = isEdge;
        InvalidateVisual();
    }

    private TextLayout LayoutText(double width, IBrush? brush) => new(
        _segment!.Text, new Typeface(FontFamily, FontStyle.Normal, FontWeight), FontSize, brush, textTrimming: TextTrimming.CharacterEllipsis, maxWidth: width, maxLines: 1);

    protected override Size MeasureOverride(Size availableSize) => new(0, BarHeight);

    protected override Size ArrangeOverride(Size finalSize) => finalSize;

    private Geometry Shape(Size size)
    {
        var (w, h) = (size.Width, size.Height);
        if (_look != SegmentLook.Arrows)
            return new RectangleGeometry(new Rect(size));

        // As on the left. The right side is its mirror image.
        var points = new List<Point> { new(0, 0), new(w - Depth, 0), new(w, h / 2), new(w - Depth, h), new(0, h) };
        if (!_isEdge)
            points.Add(new(Depth, h / 2));
        return new PolylineGeometry(IsLeft ? points : points.Select(p => new Point(w - p.X, p.Y)), true);
    }

    public bool HitTest(Point point) => IsFitting && Shape(Bounds.Size).FillContains(point);

    public override void Render(DrawingContext context)
    {
        if (_segment is not { } segment || !IsFitting)
            return;
        var palette = Palette.Current;
        var size = Bounds.Size;
        var colors = palette.Segment(Kind, segment.Claude == ClaudeState.NeedsUser);
        var text = _look == SegmentLook.Plain ? colors.Subtle : colors.Text;
        var shape = Shape(size);
        if (_look == SegmentLook.Arrows)
            context.DrawGeometry(colors.Background, null, shape);
        else if (_look == SegmentLook.Boxes)
            context.DrawRectangle(null, new Pen(text), new Rect(size).Deflate(0.5));
        if (Kind == SegmentKind.Progress)
            DrawProgress(context, segment.Progress, shape, size, text);
        if (_look == SegmentLook.Plain && !_isEdge)
            DrawSeparator(context, size);
        if (CanClick && (IsPointerOver || IsPressed))
            context.DrawGeometry(IsPressed ? palette.Pressed : palette.Hover, null, shape);

        var (outer, inner) = Paddings(_isEdge);
        var x = IsLeft ? outer : inner;
        var width = size.Width - outer - inner - IconWidth;
        if (IconOf(segment) is { } icon)
        {
            var turn = segment is { Kind: SegmentKind.Sessions, Claude: ClaudeState.Working } ? Turning.Next(this) : Matrix.Identity;
            using (context.PushTransform(turn * Matrix.CreateScale(IconSize / 16, IconSize / 16) * Matrix.CreateTranslation(x, (size.Height - IconSize) / 2)))
                context.DrawGeometry(null, new Pen(text, 1.6, null, PenLineCap.Round, PenLineJoin.Round), icon);
            x += IconSpace;
        }

        // Rounding must not cost the last letter.
        using var layout = LayoutText(Math.Max(1, width + 0.5), text);
        layout.Draw(context, new Point(x, Math.Round((size.Height - layout.Height) / 2)));
        if (Classes.Contains(":focus-visible"))
            context.DrawRectangle(null, new Pen(text), new Rect(x - IconWidth - 4, 3.5, width + IconWidth + 8, size.Height - 7), 2, 2);
    }

    private void DrawProgress(DrawingContext context, double? progress, Geometry shape, Size size, IBrush text)
    {
        var (from, to) = (0.0, progress ?? 0);
        if (progress is null)
        {
            // Stands still in the middle if the user wants no animations.
            var isMoving = Motion.IsWanted;
            from = isMoving ? Environment.TickCount64 % 1600 / 1600.0 * 1.3 - 0.3 : 0.35;
            to = from + 0.3;
            if (isMoving)
                TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => InvalidateVisual());
        }

        var fill = new Rect(from * size.Width, 0, (to - from) * size.Width, size.Height);
        if (_look == SegmentLook.Arrows)
        {
            using (context.PushGeometryClip(shape))
                context.FillRectangle(Palette.Current.SegmentProgress, fill);
            return;
        }

        // Only a line, because a filled background would change the contrast of the text.
        using (context.PushClip(new Rect(size)))
            context.FillRectangle(text, fill.WithY(size.Height - 3).WithHeight(3));
    }

    private void DrawSeparator(DrawingContext context, Size size)
    {
        var tip = IsLeft ? 3.0 : size.Width - 3;
        var back = IsLeft ? -3.0 : 3;
        var pen = new Pen(Palette.Current.SecondaryText);
        var y = size.Height / 2;
        context.DrawLine(pen, new Point(tip + back, y - 4), new Point(tip, y));
        context.DrawLine(pen, new Point(tip, y), new Point(tip + back, y + 4));
    }

    private static Geometry? IconOf(Segment segment) => segment.Kind switch
    {
        SegmentKind.Branch => segment.IsBranch ? BranchIcon : CommitIcon,
        SegmentKind.Changes => PenIcon,
        SegmentKind.Conflicts => WarningIcon,
        SegmentKind.FreeSpace => DiskIcon,
        SegmentKind.Sessions => ClaudeMark.ShapeOf(segment.Claude ?? ClaudeState.Ready),
        _ => null,
    };

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsPointerOverProperty || change.Property == IsPressedProperty || change.Property == IsFocusedProperty)
            InvalidateVisual();
        else if (change.Property == FontFamilyProperty)
            InvalidateMeasure();
    }
}
