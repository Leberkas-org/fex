namespace Fex.Core.Folders;

public enum SortColumn
{
    Name,
    Modified,
    Type,
    Size,
}

public sealed record FolderSort(SortColumn Column, bool Descending)
{
    public static FolderSort Default { get; } = new(SortColumn.Name, false);
}

/// <summary>Which items of a folder are shown, and in which order.</summary>
public sealed record Arrangement(FolderSort Sort, string Filter, bool ShowHidden)
{
    public static Arrangement Default { get; } = new(FolderSort.Default, "", false);
}

public interface IFileTypeNames
{
    /// <summary>The type Windows shows for an item, such as "Text Document".</summary>
    string GetTypeName(FolderItem item);
}

/// <summary>Sorts and filters items. Takes noticeable time for large folders, so never call it on the UI thread.</summary>
public sealed class ItemArranger(IComparer<string> nameComparer, IFileTypeNames typeNames)
{
    public FolderItem[] Arrange(IEnumerable<FolderItem> items, Arrangement arrangement)
    {
        var filter = arrangement.Filter.Trim();
        var shown = items
            .Where(i => !i.IsProtected && (arrangement.ShowHidden || !i.IsHidden))
            .Where(i => filter.Length == 0 || i.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            .ToArray();

        Array.Sort(shown, CreateComparer(arrangement.Sort));
        return shown;
    }

    private IComparer<FolderItem> CreateComparer(FolderSort sort)
    {
        // Looking up a type name is too slow to repeat for every comparison.
        var types = new Dictionary<string, string>();
        string TypeOf(FolderItem item)
        {
            var key = item.IsFolder ? "\\" : item.Extension;
            if (!types.TryGetValue(key, out var name))
                types[key] = name = typeNames.GetTypeName(item);
            return name;
        }

        Comparison<FolderItem> byColumn = sort.Column switch
        {
            SortColumn.Name => (_, _) => 0,
            SortColumn.Modified => (a, b) => a.Modified.CompareTo(b.Modified),
            SortColumn.Type => (a, b) => string.Compare(TypeOf(a), TypeOf(b), StringComparison.CurrentCultureIgnoreCase),
            SortColumn.Size => (a, b) => a.Size.CompareTo(b.Size),
            _ => throw new ArgumentOutOfRangeException(nameof(sort)),
        };
        var direction = sort.Descending ? -1 : 1;

        return Comparer<FolderItem>.Create((a, b) =>
        {
            // Explorer keeps folders together: first when ascending, last when descending by date, type or size.
            if (a.IsFolder != b.IsFolder)
            {
                var foldersFirst = a.IsFolder ? -1 : 1;
                return sort.Column == SortColumn.Name ? foldersFirst : foldersFirst * direction;
            }

            var result = byColumn(a, b);
            if (result == 0)
                result = nameComparer.Compare(a.Name, b.Name);
            if (result == 0)
                result = string.CompareOrdinal(a.Name, b.Name);
            return result * direction;
        });
    }
}
