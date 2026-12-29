using Avalonia;
using Avalonia.Input;
using Fex.Core.Settings;

namespace Fex.App.Files;

/// <summary>
/// Where the items of a folder are, for one view and window size. Pure arithmetic, so that a folder of any size costs
/// nothing until its items are drawn.
/// </summary>
public abstract record ItemLayout(int Count, Size Viewport)
{
    /// <summary>Size of everything, including what is scrolled out of view.</summary>
    public abstract Size Extent { get; }

    /// <summary>The list view scrolls sideways, all others up and down.</summary>
    public virtual bool ScrollsHorizontally => false;

    public abstract int IconSize { get; }

    /// <summary>Distance of one step of the mouse wheel.</summary>
    public abstract double ScrollStep { get; }

    /// <summary>Position in the extent, before scrolling.</summary>
    public abstract Rect Bounds(int index);

    /// <summary>Items that intersect an area of the extent, as a range that may include a few others.</summary>
    protected abstract (int First, int Last) Candidates(Rect area);

    /// <summary>The item reached with an arrow or page key, or the same index at the edge.</summary>
    public abstract int Move(int index, Key key);

    public IEnumerable<int> Intersecting(Rect area)
    {
        var (first, last) = Candidates(area);
        for (var i = Math.Max(0, first); i <= Math.Min(Count - 1, last); i++)
        {
            if (Bounds(i).Intersects(area))
                yield return i;
        }
    }

    public int HitTest(Point point)
    {
        foreach (var index in Intersecting(new Rect(point, new Size(1, 1))))
        {
            if (Bounds(index).Contains(point))
                return index;
        }

        return -1;
    }

    protected int Clamp(int index, int fallback) => index >= 0 && index < Count ? index : fallback;

    public static ItemLayout Create(FolderViewMode mode, int count, Size viewport, double detailsWidth) => mode switch
    {
        FolderViewMode.Details => new DetailsLayout(count, viewport, detailsWidth),
        FolderViewMode.List => new ListLayout(count, viewport),
        FolderViewMode.SmallIcons => new GridLayout(count, viewport, new Size(230, 28), 16, IsTile: true),
        FolderViewMode.Tiles => new GridLayout(count, viewport, new Size(260, 64), 48, IsTile: true),
        FolderViewMode.MediumIcons => new GridLayout(count, viewport, new Size(104, 100), 48, IsTile: false),
        FolderViewMode.LargeIcons => new GridLayout(count, viewport, new Size(120, 148), 96, IsTile: false),
        FolderViewMode.ExtraLargeIcons => new GridLayout(count, viewport, new Size(272, 308), 256, IsTile: false),
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };
}

/// <summary>One item per row, with columns.</summary>
public sealed record DetailsLayout(int Count, Size Viewport, double Width) : ItemLayout(Count, Viewport)
{
    public const double RowHeight = 28;

    public override Size Extent => new(Width, Count * RowHeight);
    public override int IconSize => 16;
    public override double ScrollStep => RowHeight * 3;

    public override Rect Bounds(int index) => new(0, index * RowHeight, Width, RowHeight);

    protected override (int First, int Last) Candidates(Rect area) =>
        ((int)(area.Top / RowHeight), (int)(area.Bottom / RowHeight));

    public override int Move(int index, Key key)
    {
        var page = Math.Max(1, (int)(Viewport.Height / RowHeight) - 1);
        return key switch
        {
            Key.Up => Clamp(index - 1, index),
            Key.Down => Clamp(index + 1, index),
            Key.PageUp => Math.Max(0, index - page),
            Key.PageDown => Math.Min(Count - 1, index + page),
            _ => index,
        };
    }
}

/// <summary>Columns filled from top to bottom.</summary>
public sealed record ListLayout(int Count, Size Viewport) : ItemLayout(Count, Viewport)
{
    private const double RowHeight = 28, ColumnWidth = 260;

    private int Rows => Math.Max(1, (int)(Viewport.Height / RowHeight));

    public override Size Extent => new((Count + Rows - 1) / Rows * ColumnWidth, Math.Min(Count, Rows) * RowHeight);
    public override bool ScrollsHorizontally => true;
    public override int IconSize => 16;
    public override double ScrollStep => ColumnWidth;

    public override Rect Bounds(int index) =>
        new(index / Rows * ColumnWidth, index % Rows * RowHeight, ColumnWidth - 8, RowHeight);

    protected override (int First, int Last) Candidates(Rect area) =>
        ((int)(area.Left / ColumnWidth) * Rows, ((int)(area.Right / ColumnWidth) + 1) * Rows - 1);

    public override int Move(int index, Key key)
    {
        var page = Math.Max(1, (int)(Viewport.Width / ColumnWidth)) * Rows;
        return key switch
        {
            Key.Up => Clamp(index - 1, index),
            Key.Down => Clamp(index + 1, index),
            Key.Left => Clamp(index - Rows, index),
            Key.Right => Clamp(index + Rows, index / Rows < (Count - 1) / Rows ? Count - 1 : index),
            Key.PageUp => Math.Max(0, index - page),
            Key.PageDown => Math.Min(Count - 1, index + page),
            _ => index,
        };
    }
}

/// <summary>Rows of equally large cells.</summary>
/// <param name="IsTile">Text to the right of the icon instead of below it.</param>
public sealed record GridLayout(int Count, Size Viewport, Size Cell, int IconSize, bool IsTile) : ItemLayout(Count, Viewport)
{
    private const double Margin = 8;

    public override int IconSize { get; } = IconSize;

    private int Columns => Math.Max(1, (int)((Viewport.Width - Margin) / Cell.Width));

    public override Size Extent => new(Viewport.Width, (Count + Columns - 1) / Columns * Cell.Height + Margin);
    public override double ScrollStep => Math.Clamp(Cell.Height, 60, 150);

    public override Rect Bounds(int index) => new(
        Margin + index % Columns * Cell.Width, Margin / 2 + index / Columns * Cell.Height, Cell.Width - 4, Cell.Height - 4);

    protected override (int First, int Last) Candidates(Rect area) =>
        ((int)((area.Top - Margin) / Cell.Height) * Columns, ((int)(area.Bottom / Cell.Height) + 1) * Columns - 1);

    public override int Move(int index, Key key)
    {
        var page = Math.Max(1, (int)(Viewport.Height / Cell.Height)) * Columns;
        return key switch
        {
            Key.Left => Clamp(index - 1, index),
            Key.Right => Clamp(index + 1, index),
            Key.Up => Clamp(index - Columns, index),
            Key.Down => Clamp(index + Columns, index / Columns < (Count - 1) / Columns ? Count - 1 : index),
            Key.PageUp => Clamp(index - page, index % Columns),
            Key.PageDown => Clamp(index + page, Count - 1),
            _ => index,
        };
    }
}
