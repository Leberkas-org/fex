using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Fex.Core.Folders;
using Fex.Windows.Interop;

namespace Fex.Windows;

/// <summary>Compares names the way Explorer does, so that "file2" comes before "file10".</summary>
public sealed class ExplorerNameComparer : IComparer<string>
{
    public int Compare(string? x, string? y) => Native.StrCmpLogicalW(x ?? "", y ?? "");
}

public sealed class ShellTypeNames : IFileTypeNames
{
    private const uint UseFileAttributes = 0x10, TypeName = 0x400;

    private readonly ConcurrentDictionary<string, string> _names = new();

    public string GetTypeName(FolderItem item) => item switch
    {
        DriveItem drive => DriveTypeName(drive.Type),
        { IsFolder: true } => _names.GetOrAdd("\\", _ => Query("folder", FileAttributes.Directory)),
        _ => _names.GetOrAdd(item.Extension, static extension => Query("file" + extension, FileAttributes.Normal)),
    };

    private static string DriveTypeName(DriveType type) => type switch
    {
        DriveType.Fixed => "Local Disk",
        DriveType.Removable => "USB Drive",
        DriveType.CDRom => "CD Drive",
        DriveType.Network => "Network Drive",
        DriveType.Ram => "RAM Disk",
        _ => "Drive",
    };

    private static unsafe string Query(string name, FileAttributes attributes)
    {
        // With these flags Windows only looks at the name, not at the disk.
        ShellFileInfo info = default;
        Native.SHGetFileInfoW(name, (uint)attributes, &info, (uint)sizeof(ShellFileInfo), UseFileAttributes | TypeName);
        return new string(info.TypeName);
    }
}

public static class KnownFolders
{
    private static readonly Guid
        Profile = new("5E6C858F-0E22-4760-9AFE-EA3317B67173"),
        Downloads = new("374DE290-123F-4565-9164-39C4925E467B"),
        Desktop = new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641"),
        Screenshots = new("B7BEDE81-DF94-4682-A7D8-57A52620B86F");

    /// <summary>The folders pinned to Quick access on the first start, wherever the user has moved them.</summary>
    public static IEnumerable<string> ForQuickAccess() => Find([Profile, Downloads, Desktop, Screenshots]);

    /// <summary>
    /// The same folders, whether they exist or not. Does not touch them, because one that was moved to a server that does not
    /// answer would delay the start.
    /// </summary>
    public static DefaultPins Defaults() => new(PathOf(Profile), PathOf(Downloads), PathOf(Desktop), PathOf(Screenshots));

    private static string? PathOf(Guid id)
    {
        const uint dontVerify = 0x4000;
        return Path(id, dontVerify);
    }

    private static string? Path(Guid id, uint flags)
    {
        var path = Native.SHGetKnownFolderPath(id, flags, 0, out var pointer) == 0 ? Marshal.PtrToStringUni(pointer) : null;
        Marshal.FreeCoTaskMem(pointer);
        return path;
    }

    /// <summary>Leaves out folders that do not exist. Windows creates Screenshots only when it is first needed.</summary>
    internal static IEnumerable<string> Find(IEnumerable<Guid> ids)
    {
        foreach (var id in ids)
        {
            if (Path(id, 0) is { } path)
                yield return path;
        }
    }
}
