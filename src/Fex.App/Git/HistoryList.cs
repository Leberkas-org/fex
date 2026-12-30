using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Fex.App.Appearance;
using Fex.Core.Git;

namespace Fex.App.Git;

/// <summary>
/// The commits of a repository with their graph. Draws only the rows that can be seen, and lies in a scroll viewer.
/// </summary>
public sealed class HistoryList : Control
{
    public const double RowHeight = 32;
    private const double LaneWidth = 26, FirstLane = 18, Radius = 11;

    /// <summary>The scroll bar has room here when it becomes wide under the mouse.</summary>
    private const double Right = 18;
    private const int MinLanes = 2, MaxLanes = 8;

    private readonly Portraits _portraits;
    private readonly ScrollViewer _scroll;
    private Dictionary<string, int> _indexes = [];
    private ILookup<string, GitReference> _references = Array.Empty<GitReference>().ToLookup(r => r.Commit);
    private GitHead? _head;
    private int _lanes = 1;
    private int _requestedAt = -1;
    private (int First, int Last) _shown;

    public HistoryList(Portraits portraits)
    {
        _portraits = portraits;
        Focusable = true;
        ClipToBounds = true;
        _scroll = new ScrollViewer { Content = this };
        _scroll.ScrollChanged += (_, _) => OnScrolled();
    }

    /// <summary>What to put into the window.</summary>
    public ScrollViewer Scroll => _scroll;

    public GitHistory History { get; private set; } = GitHistory.Empty;

    public string? SelectedId { get; private set; }

    public int SelectedIndex => SelectedId is { } id && _indexes.TryGetValue(id, out var index) ? index : -1;

    /// <summary>The user has chosen another commit.</summary>
    public event Action? SelectionChanged;

    /// <summary>The end of what is loaded comes near.</summary>
    public event Action? MoreWanted;

    /// <summary>Other rows can be seen.</summary>
    public event Action? RowsChanged;

    internal IEnumerable<int> VisibleIndexes => History.Commits.Count == 0 ? [] : Enumerable.Range(_shown.First, _shown.Last - _shown.First + 1);

    // Content

    /// <param name="offset">Where to scroll to, for a repository that was not shown before.</param>
    public void Show(GitHistory history, IReadOnlyList<GitReference> references, GitHead? head, string? selected, double? offset)
    {
        _references = references.ToLookup(r => r.Commit);
        _head = head;
        SelectedId = selected;
        if (!ReferenceEquals(history, History))
        {
            // New commits appear at the top. What the user looks at stays where it is.
            var before = _scroll.Offset.Y;
            var top = (int)(before / RowHeight);
            var anchor = before > 0 && top < History.Commits.Count ? History.Commits[top].Id : null;
            History = history;
            _indexes = history.Commits.Select((c, i) => (c.Id, i)).ToDictionary(p => p.Id, p => p.i);
            _lanes = history.Rows.Count == 0 ? 1 : 1 + history.Rows.Max(r => r.Lines.Aggregate(r.Lane, (m, l) => Math.Max(m, l.Lane)));
            _requestedAt = -1;
            InvalidateMeasure();
            if (offset is null && anchor is not null && _indexes.TryGetValue(anchor, out var now) && now != top)
                offset = before + (now - top) * RowHeight;
        }

        if (offset is { } y)
        {
            // The new height must be known before the position can be set.
            _scroll.UpdateLayout();
            _scroll.Offset = new Vector(0, y);
        }

        OnScrolled();
        InvalidateVisual();
        RowsChanged?.Invoke();
    }

    public void Select(int index)
    {
        if (index < 0 || index >= History.Commits.Count)
            return;
        this.BringIntoView(BoundsOf(index));
        if (History.Commits[index].Id == SelectedId)
            return;
        SelectedId = History.Commits[index].Id;
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    public Rect BoundsOf(int index) => new(0, index * RowHeight, Bounds.Width, RowHeight);

    /// <summary>What a screen reader says about a commit.</summary>
    internal string NameOf(int index)
    {
        var commit = History.Commits[index];
        var labels = LabelsOf(commit).Select(l => l.IsCurrent ? $"current branch {l.Text}" : l.Text);
        return string.Join(", ", [commit.Subject, commit.Author, commit.Date.LocalDateTime.ToString("f", CultureInfo.CurrentCulture), .. labels]);
    }

    private void OnScrolled()
    {
        var count = History.Commits.Count;
        var first = Math.Clamp((int)(_scroll.Offset.Y / RowHeight), 0, Math.Max(0, count - 1));
        var last = Math.Clamp((int)((_scroll.Offset.Y + _scroll.Viewport.Height) / RowHeight), first, Math.Max(first, count - 1));
        if (_shown != (first, last))
        {
            _shown = (first, last);
            InvalidateVisual();
            RowsChanged?.Invoke();
        }

        if (History.HasMore && last > count - 100 && _requestedAt != count)
        {
            _requestedAt = count;
            MoreWanted?.Invoke();
        }
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 200 : availableSize.Width, History.Commits.Count * RowHeight);

    // Drawing

    private int LanesThatFit => Math.Min(_lanes, Math.Clamp((int)((Bounds.Width * 0.4 - 10) / LaneWidth), MinLanes, MaxLanes));

    /// <summary>All lanes that do not fit share the last one.</summary>
    private double X(int lane) => FirstLane + Math.Min(lane, LanesThatFit - 1) * LaneWidth;

    /// <summary>Where the names and subjects begin.</summary>
    internal double GraphWidth => X(LanesThatFit - 1) + 22;

    public override void Render(DrawingContext context)
    {
        var palette = Palette.Current;
        context.FillRectangle(palette.Content, new Rect(Bounds.Size));
        var commits = History.Commits;
        if (commits.Count == 0)
            return;
        var (first, last) = _shown;
        var selected = SelectedIndex;
        for (var i = first; i <= last; i++)
        {
            if (i != selected)
                continue;
            context.FillRectangle(palette.Selected, BoundsOf(i));
            if (IsFocused)
                context.DrawRectangle(new Pen(palette.IsContrast ? palette.SelectedText : palette.Accent), BoundsOf(i).Deflate(1.5));
        }

        // The line to the first hidden row begins in the last visible one.
        for (var i = Math.Max(first, 1); i <= Math.Min(last + 1, commits.Count - 1); i++)
        {
            foreach (var line in History.Rows[i].Lines)
                DrawLine(context, line, i, i == selected || i - 1 == selected);
        }

        for (var i = first; i <= last; i++)
        {
            var lane = History.Rows[i].Lane;
            _portraits.Draw(
                context, commits[i].Author, commits[i].Email, new Point(X(lane), (i + 0.5) * RowHeight), Radius, LaneBrush(lane));
            DrawText(context, i, i == selected ? palette.SelectedText : palette.Text, i == selected && palette.IsContrast);
        }
    }

    private static IBrush LaneBrush(int lane) => Palette.Current.Lanes[lane % Palette.Current.Lanes.Count];

    private void DrawLine(DrawingContext context, GraphLine line, int row, bool isOnSelection)
    {
        double from = X(line.From), to = X(line.To), top = (row - 0.5) * RowHeight, bottom = top + RowHeight;
        var pen = new Pen(LaneBrush(line.Lane), 2);
        if (from == to)
        {
            context.DrawLine(pen, new Point(from, top), new Point(to, bottom));
            return;
        }

        var curve = new StreamGeometry();
        using (var path = curve.Open())
        {
            path.BeginFigure(new Point(from, top), false);
            path.CubicBezierTo(new Point(from, top + RowHeight * 0.6), new Point(to, top + RowHeight * 0.4), new Point(to, bottom));
            path.EndFigure(false);
        }

        context.DrawGeometry(null, pen, curve);
    }

    private void DrawText(DrawingContext context, int index, IBrush brush, bool isInverted)
    {
        var palette = Palette.Current;
        var commit = History.Commits[index];
        var middle = (index + 0.5) * RowHeight;
        var x = GraphWidth;
        var date = Text(ShortDate(commit.Date.LocalDateTime, DateTime.Now), 12, isInverted ? brush : palette.SecondaryText);
        var end = Bounds.Width - Right - date.Width;
        context.DrawText(date, new Point(end, middle - date.Height / 2));
        end -= 8;

        // Names of branches may take half of the space, and the subject gets the rest.
        var labelsEnd = x + (end - x) * 0.5;
        var labels = LabelsOf(commit);
        for (var i = 0; i < labels.Count && x < labelsEnd - 24; i++)
        {
            var isLast = i == labels.Count - 1;
            var label = Text(labels[i].Text, 11, labels[i].IsCurrent ? palette.AccentText : brush, labels[i].IsCurrent, labelsEnd - x - 12);
            var box = new Rect(x, middle - 9, label.Width + 12, 18);
            context.DrawRectangle(
                labels[i].IsCurrent ? palette.Accent : null,
                new Pen(isInverted ? brush : labels[i].IsCurrent ? palette.Accent : palette.SecondaryText), box.Deflate(0.5), 3, 3);
            context.DrawText(label, new Point(x + 6, middle - label.Height / 2));
            x = box.Right + (isLast ? 6 : 4);
        }

        if (end - x > 10)
        {
            var subject = Text(commit.Subject, 13, brush, false, end - x);
            context.DrawText(subject, new Point(x, middle - subject.Height / 2));
        }
    }

    private FormattedText Text(string text, double size, IBrush brush, bool isBold = false, double maxWidth = double.PositiveInfinity)
    {
        var typeface = new Typeface(GetValue(Avalonia.Controls.Documents.TextElement.FontFamilyProperty), weight: isBold ? FontWeight.Bold : FontWeight.Normal);
        var formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, size, brush)
        {
            MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis,
        };
        if (!double.IsInfinity(maxWidth))
            formatted.MaxTextWidth = Math.Max(1, maxWidth);
        return formatted;
    }

    /// <summary>The current branch comes first, then other branches and tags.</summary>
    internal IReadOnlyList<(string Text, bool IsCurrent)> LabelsOf(GitCommit commit)
    {
        var labels = _references[commit.Id].OrderBy(r => r.Kind)
            .Select(r => (r.Name, IsCurrent: r.Kind == GitReferenceKind.Branch && r.Name == _head?.Branch))
            .OrderByDescending(l => l.IsCurrent).ToList();
        if (_head is { Branch: null } && _head.Commit == commit.Id)
            labels.Insert(0, ("HEAD", true));
        return labels;
    }

    internal static string ShortDate(DateTime date, DateTime now)
    {
        var days = (now.Date - date.Date).Days;
        return days switch
        {
            0 => date.ToString("t", CultureInfo.CurrentCulture),
            1 => "Yesterday",
            > 1 and < 7 => date.ToString("ddd", CultureInfo.CurrentCulture),
            _ => date.ToString("d", CultureInfo.CurrentCulture),
        };
    }

    // Input

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        Select((int)(e.GetPosition(this).Y / RowHeight));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var count = History.Commits.Count;
        if (e.Handled || count == 0 || e.KeyModifiers != KeyModifiers.None)
            return;
        var page = Math.Max(1, (int)(_scroll.Viewport.Height / RowHeight) - 1);
        var current = SelectedIndex;
        var next = e.Key switch
        {
            Key.Up => current - 1,
            Key.Down => current + 1,
            Key.PageUp => current - page,
            Key.PageDown => current + page,
            Key.Home => 0,
            Key.End => count - 1,
            _ => (int?)null,
        };
        if (next is null)
            return;
        Select(Math.Clamp(next.Value, 0, count - 1));
        e.Handled = true;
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
        _portraits.Changed += InvalidateVisual;
        Palette.Current.Changed += InvalidateVisual;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _portraits.Changed -= InvalidateVisual;
        Palette.Current.Changed -= InvalidateVisual;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new HistoryAutomationPeer(this);
}
