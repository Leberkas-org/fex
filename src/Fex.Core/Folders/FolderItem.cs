using Fex.Core.Locations;

namespace Fex.Core.Folders;

/// <summary>One entry of a location, with only the details that are known without opening it.</summary>
/// <param name="Name">Unique within its location; the file name for real files and folders.</param>
/// <param name="Path">Full path of the file, folder or drive.</param>
public record FolderItem(string Name, string Path, FileAttributes Attributes, long Size, DateTime Modified)
{
    /// <summary>Only set in Quick access. Everywhere else, folders look as in Windows.</summary>
    public FolderSymbol Symbol { get; init; }

    public bool IsFolder => (Attributes & FileAttributes.Directory) != 0;

    public bool IsHidden => (Attributes & FileAttributes.Hidden) != 0;

    /// <summary>Marked both hidden and system. Never shown.</summary>
    public bool IsProtected => IsHidden && (Attributes & FileAttributes.System) != 0;

    /// <summary>Lower case, with the dot. Empty for folders.</summary>
    public string Extension => IsFolder ? "" : System.IO.Path.GetExtension(Name).ToLowerInvariant();

    /// <summary>Name for display. A name such as ".gitignore" is never reduced to nothing.</summary>
    public string DisplayName(bool showExtension)
    {
        if (showExtension || IsFolder)
            return Name;
        var shortened = System.IO.Path.GetFileNameWithoutExtension(Name);
        return shortened.Length == 0 ? Name : shortened;
    }

    public static FolderItem ForFolder(FolderLocation folder, string? name = null) =>
        new(name ?? folder.DisplayName, folder.Path, FileAttributes.Directory, 0, default);
}

/// <summary>A drive on the This PC page. Capacity is unknown until the drive has answered.</summary>
public sealed record DriveItem(string Name, string Path, DriveType Type, bool IsReady, long Free, long Total)
    : FolderItem(Name, Path, FileAttributes.Directory, 0, default)
{
    /// <summary>Volume name. <see cref="FolderItem.Name"/> stays the drive letter, which is unique.</summary>
    public string Label { get; init; } = "";
}
