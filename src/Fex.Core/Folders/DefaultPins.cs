using Fex.Core.Locations;

namespace Fex.Core.Folders;

/// <summary>What is drawn on a folder that Windows shows without an icon of its own.</summary>
public enum FolderSymbol
{
    None,
    Person,
    Picture,
}

/// <summary>
/// The folders Quick access starts with, where Windows has them now. They need not exist. Pins are compared with them, so
/// that a default folder is recognized even after it was unpinned and pinned again.
/// </summary>
public sealed class DefaultPins(string? profile, string? downloads, string? desktop, string? screenshots)
{
    private readonly FolderLocation? _profile = Parse(profile), _screenshots = Parse(screenshots);
    private readonly FolderLocation? _downloads = Parse(downloads), _desktop = Parse(desktop);

    public static DefaultPins None { get; } = new(null, null, null, null);

    public bool Contains(FolderLocation folder) =>
        folder.Equals(_profile) || folder.Equals(_downloads) || folder.Equals(_desktop) || folder.Equals(_screenshots);

    /// <summary>The item that stands for a pinned folder.</summary>
    public FolderItem ItemFor(FolderLocation pin, string? name = null) => FolderItem.ForFolder(pin, name) with
    {
        Symbol = pin.Equals(_profile) ? FolderSymbol.Person : pin.Equals(_screenshots) ? FolderSymbol.Picture : FolderSymbol.None,
    };

    private static FolderLocation? Parse(string? path) =>
        path is not null && LocationParser.TryParse(path, out var location, out _) ? location as FolderLocation : null;
}
