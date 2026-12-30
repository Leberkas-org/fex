namespace Fex.Core.Navigation;

/// <summary>Something a tab can show. Virtual shell locations can be added later as further cases.</summary>
public abstract record Location
{
    private protected Location() { }

    public static ThisPcLocation ThisPc { get; } = new();

    public static QuickAccessLocation QuickAccess { get; } = new();

    /// <summary>Short name for tabs, tree nodes and address segments.</summary>
    public abstract string DisplayName { get; }

    /// <summary>Text shown when the address bar is edited. Parsing it yields the same location.</summary>
    public abstract string Address { get; }

    /// <summary>The location "up" leads to, or null if there is none.</summary>
    public abstract Location? Parent { get; }

    /// <summary>This location and all its parents, outermost first.</summary>
    public IReadOnlyList<Location> Segments()
    {
        var segments = new List<Location>();
        for (Location? current = this; current is not null; current = current.Parent)
            segments.Add(current);
        segments.Reverse();
        return segments;
    }

    public sealed override string ToString() => Address;
}

public sealed record ThisPcLocation : Location
{
    internal ThisPcLocation() { }

    public override string DisplayName => "This PC";
    public override string Address => "This PC";
    public override Location? Parent => null;
}

public sealed record QuickAccessLocation : Location
{
    internal QuickAccessLocation() { }

    public override string DisplayName => "Quick access";
    public override string Address => "Quick access";
    public override Location? Parent => null;
}

/// <summary>A folder, drive root or network share with an absolute, normalized path.</summary>
public sealed record FolderLocation : Location
{
    private readonly string _root;

    internal FolderLocation(string normalizedPath)
    {
        Path = normalizedPath;
        _root = System.IO.Path.GetPathRoot(normalizedPath)!;
    }

    public string Path { get; }

    public bool IsNetworkPath => Path.StartsWith(@"\\", StringComparison.Ordinal);

    /// <summary>True for a drive root or a network share.</summary>
    public bool IsRoot => Path.Length <= _root.Length;

    /// <summary>What can become unresponsive as a whole: a server, or a drive.</summary>
    public string Device => IsNetworkPath ? Path[..Path.IndexOf('\\', 2)] : _root;

    public override string DisplayName
    {
        get
        {
            if (!IsRoot)
                return System.IO.Path.GetFileName(Path);
            return IsNetworkPath ? $"{Path[(Device.Length + 1)..]} ({Device})" : _root.TrimEnd('\\');
        }
    }

    public override string Address => Path;

    public override Location Parent => IsRoot ? ThisPc : new FolderLocation(System.IO.Path.GetDirectoryName(Path)!);

    public FolderLocation Child(string name) => new(System.IO.Path.Combine(Path, name));

    public bool Equals(FolderLocation? other) =>
        other is not null && string.Equals(Path, other.Path, StringComparison.OrdinalIgnoreCase);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Path);
}
