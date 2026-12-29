using Fex.Core.Folders;
using Fex.Core.Settings;

namespace Fex.App.Files;

/// <summary>Order and widths of the details columns.</summary>
public static class DetailsColumns
{
    public const double MinWidth = 48;

    private static readonly ColumnWidth[] Defaults =
    [
        new(SortColumn.Name, 340),
        new(SortColumn.Modified, 150),
        new(SortColumn.Type, 170),
        new(SortColumn.Size, 100),
    ];

    /// <summary>Always contains every column once, even if a saved view is from another version.</summary>
    public static IReadOnlyList<ColumnWidth> Of(FolderView view)
    {
        if (view.Columns.Count == 0)
            return Defaults;
        var saved = view.Columns.DistinctBy(c => c.Column).ToList();
        return [.. saved, .. Defaults.Where(d => saved.All(s => s.Column != d.Column))];
    }

    public static double TotalWidth(FolderView view) => Of(view).Sum(c => c.Width);

    public static string Title(SortColumn column) => column switch
    {
        SortColumn.Name => "Name",
        SortColumn.Modified => "Date modified",
        SortColumn.Type => "Type",
        SortColumn.Size => "Size",
        _ => throw new ArgumentOutOfRangeException(nameof(column)),
    };

    public static FolderView Resize(FolderView view, SortColumn column, double width) => view with
    {
        Columns = [.. Of(view).Select(c => c.Column == column ? c with { Width = Math.Max(MinWidth, Math.Round(width)) } : c)],
    };

    /// <summary>Moves a column to the place of another one.</summary>
    public static FolderView Move(FolderView view, SortColumn column, int index)
    {
        var columns = Of(view).ToList();
        var moved = columns.Single(c => c.Column == column);
        columns.Remove(moved);
        columns.Insert(Math.Clamp(index, 0, columns.Count), moved);
        return view with { Columns = columns };
    }
}
