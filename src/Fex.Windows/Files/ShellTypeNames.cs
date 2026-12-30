using System.Collections.Concurrent;
using Fex.Core.Files;
using Fex.Windows.Interop;

namespace Fex.Windows.Files;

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
