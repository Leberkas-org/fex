using System.Runtime.InteropServices;
using Fex.Core.Navigation;
using Fex.Windows.Interop;

namespace Fex.Windows.Navigation;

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
