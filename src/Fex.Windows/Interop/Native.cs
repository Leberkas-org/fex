using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Fex.Windows.Interop;

internal static partial class Native
{
    public static readonly Guid ShellItemId = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");
    public static readonly Guid ContextMenuId = new("000214e4-0000-0000-c000-000000000046");
    public static readonly Guid DataObjectId = new("0000010e-0000-0000-c000-000000000046");
    public static readonly Guid DropTargetId = new("00000122-0000-0000-c000-000000000046");
    public static readonly Guid ShellFolderId = new("000214e6-0000-0000-c000-000000000046");
    public static readonly Guid FolderObject = new("3981e224-f559-11d3-8e3a-00c04f6837d5");
    public static readonly Guid UiObject = new("3981e225-f559-11d3-8e3a-00c04f6837d5");
    public static readonly Guid DataObjectHandler = new("b8c0bd9f-ed24-455c-83e6-d5390c4fe8c4");

    [StructLayout(LayoutKind.Sequential)]
    public struct Message
    {
        public nint Window;
        public uint Id;
        public nint WParam, LParam;
        public uint Time;
        public int X, Y;
    }

    private static readonly StrategyBasedComWrappers Wrappers = new();

    /// <summary>Wraps a COM pointer and gives up the caller's reference.</summary>
    public static T Wrap<T>(nint pointer)
    {
        try { return (T)Wrappers.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.None); }
        finally { Marshal.Release(pointer); }
    }

    public static nint Unwrap(object managed) => Wrappers.GetOrCreateComInterfaceForObject(managed, CreateComInterfaceFlags.None);

    public static IShellItem Item(string path)
    {
        Check(SHCreateItemFromParsingName(path, 0, ShellItemId, out var item));
        return item;
    }

    public static T Bind<T>(this IShellItem item, Guid handler, Guid iid)
    {
        item.BindToHandler(0, handler, iid, out var pointer);
        return Wrap<T>(pointer);
    }

    public static string Name(this IShellItem item, uint form = 0x80028000)
    {
        var text = item.GetDisplayName(form);
        try { return Marshal.PtrToStringUni(text)!; }
        finally { Marshal.FreeCoTaskMem(text); }
    }

    /// <summary>
    /// One shell object for several items, which must be in the same folder. Returns a counted pointer.
    /// </summary>
    public static unsafe nint BindItems(IReadOnlyList<string> paths, Guid handler, Guid iid)
    {
        var pidls = new nint[paths.Count];
        try
        {
            for (var i = 0; i < pidls.Length; i++)
            {
                pidls[i] = ILCreateFromPathW(paths[i]);
                if (pidls[i] == 0)
                    throw new FileNotFoundException($"'{paths[i]}' could not be found.", paths[i]);
            }

            nint array;
            fixed (nint* first = pidls)
                Check(SHCreateShellItemArrayFromIDLists((uint)pidls.Length, first, out array));
            Wrap<IShellItemArray>(array).BindToHandler(0, handler, iid, out var result);
            return result;
        }
        finally
        {
            foreach (var pidl in pidls)
                ILFree(pidl);
        }
    }

    /// <summary>A new object of a class that runs in this process.</summary>
    public static T Create<T>(Guid classId, Guid iid)
    {
        const uint inProcess = 1;
        Check(CoCreateInstance(classId, 0, inProcess, iid, out var pointer));
        return Wrap<T>(pointer);
    }

    public static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(string path, nint bindContext, in Guid iid, out IShellItem item);

    public const nint AllWindows = 0xFFFF;
    public const uint SettingChange = 0x001A, AbortIfHung = 0x0002;

    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint SendMessageTimeoutW(nint window, uint message, nint wParam, string lParam, uint flags, uint milliseconds, out nint result);

    [LibraryImport("ole32")] public static partial int OleInitialize(nint reserved);
    [LibraryImport("ole32")] public static partial void OleUninitialize();
    [LibraryImport("ole32")] public static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint result);
    [LibraryImport("ole32")] public static partial int OleSetClipboard(nint dataObject);
    [LibraryImport("ole32")] public static partial void ReleaseStgMedium(ref StgMedium medium);
    [LibraryImport("ole32")] public static partial int DoDragDrop(nint dataObject, IDropSource source, uint allowed, out uint effect);
    [LibraryImport("comctl32")] public static unsafe partial int SetWindowSubclass(nint window, delegate* unmanaged<nint, uint, nint, nint, nuint, nuint, nint> proc, nuint id, nuint data);
    [LibraryImport("comctl32")] public static unsafe partial int RemoveWindowSubclass(nint window, delegate* unmanaged<nint, uint, nint, nint, nuint, nuint, nint> proc, nuint id);
    [LibraryImport("comctl32")] public static partial nint DefSubclassProc(nint window, uint message, nint wParam, nint lParam);
    [LibraryImport("ole32")] public static partial int OleIsCurrentClipboard(nint dataObject);
    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)] public static partial nint ILCreateFromPathW(string path);
    [LibraryImport("shell32")] public static partial void ILFree(nint pidl);
    [LibraryImport("shell32")] public static unsafe partial int SHCreateShellItemArrayFromIDLists(uint count, nint* pidls, out nint array);
    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)] public static unsafe partial nint SHGetFileInfoW(string path, uint attributes, ShellFileInfo* info, uint size, uint flags);
    [LibraryImport("shell32")] public static partial int SHGetStockIconInfo(int id, uint flags, ref StockIconInfo info);
    [LibraryImport("ole32")] public static partial int PropVariantClear(ref PropertyText value);
    [LibraryImport("shell32")] public static partial int SHGetKnownFolderPath(in Guid folder, uint flags, nint token, out nint path);
    [LibraryImport("shlwapi", StringMarshalling = StringMarshalling.Utf16)] public static partial int StrCmpLogicalW(string a, string b);
    [LibraryImport("gdi32")] public static unsafe partial int GetObjectW(nint handle, int size, GdiBitmap* result);
    [LibraryImport("gdi32")] public static unsafe partial int GetDIBits(nint dc, nint bitmap, uint start, uint lines, byte* bits, BitmapHeader* info, uint usage);
    [LibraryImport("gdi32")] public static partial int DeleteObject(nint handle);
    [LibraryImport("user32")] public static partial nint GetDC(nint window);
    [LibraryImport("user32")] public static partial int ReleaseDC(nint window, nint dc);
    [LibraryImport("ole32")] public static partial int OleGetClipboard(out nint dataObject);
    [LibraryImport("shell32")] public static unsafe partial uint DragQueryFileW(nint drop, uint index, char* buffer, uint length);
    [LibraryImport("kernel32")] public static partial nint GlobalAlloc(uint flags, nuint bytes);
    [LibraryImport("kernel32")] public static partial nint GlobalLock(nint memory);
    [LibraryImport("kernel32")] public static partial int GlobalUnlock(nint memory);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial uint RegisterClipboardFormatW(string name);
    [LibraryImport("user32")] public static partial int GetMessageW(out Message message, nint window, uint first, uint last);
    [LibraryImport("user32")] public static partial int TranslateMessage(in Message message);
    [LibraryImport("user32")] public static partial nint DispatchMessageW(in Message message);
    [LibraryImport("user32")] public static partial int PeekMessageW(out Message message, nint window, uint first, uint last, uint options);
    [LibraryImport("user32")] public static partial int PostMessageW(nint window, uint message, nint wParam, nint lParam);
    [LibraryImport("user32")] public static partial uint MsgWaitForMultipleObjectsEx(uint count, in nint handles, uint milliseconds, uint wakeFor, uint options);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial nint CreateWindowExW(uint extendedStyle, string className, string? title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint module, nint parameter);
    [LibraryImport("user32")] public static partial nint GetForegroundWindow();
    [LibraryImport("user32")] public static partial nint CreatePopupMenu();
    [LibraryImport("user32")] public static partial int DestroyMenu(nint menu);
    [LibraryImport("user32")] public static partial int GetMenuItemCount(nint menu);
    [LibraryImport("user32")] public static partial uint GetMenuItemID(nint menu, int position);
    [LibraryImport("user32")] public static partial int DeleteMenu(nint menu, uint position, uint flags);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial int InsertMenuW(nint menu, uint position, uint flags, nuint id, string? text);
    [LibraryImport("user32")] public static partial int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint window, nint parameters);
    [LibraryImport("user32")] public static partial int GetCursorPos(out long point);
}
