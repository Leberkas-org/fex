using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Fex.Spikes.Shell;

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
internal partial interface IShellItem
{
    void BindToHandler(nint bindContext, in Guid handler, in Guid iid, out nint result);
    IShellItem GetParent();
    nint GetDisplayName(uint form);
    uint GetAttributes(uint mask);
    int Compare(IShellItem other, uint hint);
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2")]
internal partial interface IFileOperationProgressSink
{
    void StartOperations();
    void FinishOperations(int result);
    void PreRenameItem(uint flags, IShellItem item, string? newName);
    void PostRenameItem(uint flags, IShellItem item, string? newName, int result, IShellItem? created);
    void PreMoveItem(uint flags, IShellItem item, IShellItem folder, string? newName);
    void PostMoveItem(uint flags, IShellItem item, IShellItem folder, string? newName, int result, IShellItem? created);
    void PreCopyItem(uint flags, IShellItem item, IShellItem folder, string? newName);
    void PostCopyItem(uint flags, IShellItem item, IShellItem folder, string? newName, int result, IShellItem? created);
    void PreDeleteItem(uint flags, IShellItem item);
    void PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? created);
    void PreNewItem(uint flags, IShellItem folder, string? newName);
    void PostNewItem(uint flags, IShellItem folder, string? newName, string? template, uint attributes, int result, IShellItem? created);
    void UpdateProgress(uint total, uint done);
    void ResetTimer();
    void PauseTimer();
    void ResumeTimer();
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
internal partial interface IFileOperation
{
    uint Advise(IFileOperationProgressSink sink);
    void Unadvise(uint cookie);
    void SetOperationFlags(uint flags);
    void SetProgressMessage(string message);
    void SetProgressDialog(nint dialog);
    void SetProperties(nint properties);
    void SetOwnerWindow(nint window);
    void ApplyPropertiesToItem(IShellItem item);
    void ApplyPropertiesToItems(nint items);
    void RenameItem(IShellItem item, string newName, IFileOperationProgressSink? sink);
    void RenameItems(nint items, string newName);
    void MoveItem(IShellItem item, IShellItem folder, string? newName, IFileOperationProgressSink? sink);
    void MoveItems(nint items, IShellItem folder);
    void CopyItem(IShellItem item, IShellItem folder, string? newName, IFileOperationProgressSink? sink);
    void CopyItems(nint items, IShellItem folder);
    void DeleteItem(IShellItem item, IFileOperationProgressSink? sink);
    void DeleteItems(nint items);
    void NewItem(IShellItem folder, uint attributes, string name, string? template, IFileOperationProgressSink? sink);
    [PreserveSig] int PerformOperations();
    int GetAnyOperationsAborted();
}

[GeneratedComInterface, Guid("70629033-e363-4a28-a567-0db78006e6d7")]
internal partial interface IEnumShellItems
{
    [PreserveSig] int Next(uint count, out IShellItem? item, out uint fetched);
}

[GeneratedComInterface, Guid("000214e6-0000-0000-c000-000000000046")]
internal partial interface IShellFolder
{
    void ParseDisplayName(nint window, nint bindContext, nint name, nint eaten, out nint pidl, nint attributes);
    [PreserveSig] int EnumObjects(nint window, uint flags, out nint result);
    void BindToObject(nint pidl, nint bindContext, in Guid iid, out nint result);
    void BindToStorage(nint pidl, nint bindContext, in Guid iid, out nint result);
    [PreserveSig] int CompareIDs(nint lParam, nint first, nint second);
    void CreateViewObject(nint window, in Guid iid, out nint result);
}

[GeneratedComInterface, Guid("000214e4-0000-0000-c000-000000000046")]
internal partial interface IContextMenu
{
    [PreserveSig] int QueryContextMenu(nint menu, uint index, uint first, uint last, uint flags);
    [PreserveSig] int InvokeCommand(in InvokeInfo info);
    [PreserveSig] int GetCommandString(nuint id, uint type, nint reserved, nint name, uint length);
}

[GeneratedComInterface, Guid("000214f4-0000-0000-c000-000000000046")]
internal partial interface IContextMenu2 : IContextMenu
{
    [PreserveSig] int HandleMenuMsg(uint message, nint wParam, nint lParam);
}

[GeneratedComInterface, Guid("bcfce0a0-ec17-11d0-8d10-00a0c90f2719")]
internal partial interface IContextMenu3 : IContextMenu2
{
    [PreserveSig] int HandleMenuMsg2(uint message, nint wParam, nint lParam, out nint result);
}

[GeneratedComInterface, Guid("0000010e-0000-0000-c000-000000000046")]
internal partial interface IDataObject
{
    [PreserveSig] int GetData(in FormatEtc format, out StgMedium medium);
    [PreserveSig] int GetDataHere(in FormatEtc format, ref StgMedium medium);
    [PreserveSig] int QueryGetData(in FormatEtc format);
    [PreserveSig] int GetCanonicalFormatEtc(in FormatEtc format, out FormatEtc result);
    [PreserveSig] int SetData(in FormatEtc format, in StgMedium medium, int release);
}

[GeneratedComInterface, Guid("00000121-0000-0000-c000-000000000046")]
internal partial interface IDropSource
{
    [PreserveSig] int QueryContinueDrag(int escapePressed, uint keyState);
    [PreserveSig] int GiveFeedback(uint effect);
}

[GeneratedComInterface, Guid("00000122-0000-0000-c000-000000000046")]
internal partial interface IDropTarget
{
    [PreserveSig] int DragEnter(nint dataObject, uint keyState, long point, ref uint effect);
    [PreserveSig] int DragOver(uint keyState, long point, ref uint effect);
    [PreserveSig] int DragLeave();
    [PreserveSig] int Drop(nint dataObject, uint keyState, long point, ref uint effect);
}

[StructLayout(LayoutKind.Sequential)]
internal struct InvokeInfo
{
    public int Size; public uint Mask; public nint Window; public nint Verb; public nint Parameters; public nint Directory;
    public int Show; public uint HotKey; public nint Icon; public nint Title; public nint VerbW; public nint ParametersW;
    public nint DirectoryW; public nint TitleW; public int X; public int Y;
}

[StructLayout(LayoutKind.Sequential)]
internal struct FormatEtc { public ushort Format; public nint Device; public uint Aspect; public int Index; public uint Medium; }

[StructLayout(LayoutKind.Sequential)]
internal struct StgMedium { public uint Medium; public nint Handle; public nint Release; }

[StructLayout(LayoutKind.Sequential)]
internal struct MenuItemInfo
{
    public int Size; public uint Mask; public uint Type; public uint State; public uint Id; public nint SubMenu;
    public nint Checked; public nint Unchecked; public nuint Data; public nint Text; public uint Length; public nint Bitmap;
}

[StructLayout(LayoutKind.Sequential)]
internal struct Message { public nint Window; public uint Id; public nint WParam; public nint LParam; public uint Time; public int X; public int Y; public uint Private; }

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
        SHCreateItemFromParsingName(path, 0, ShellItemId, out var item);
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

    public static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    /// <summary>Runs shell work on its own STA thread and rethrows failures.</summary>
    public static void RunSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            Check(OleInitialize(0));
            try { action(); }
            catch (Exception e) { failure = e; }
            finally { OleUninitialize(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new InvalidOperationException("STA work failed", failure);
    }

    public static bool PumpUntil(Func<bool> done, int timeoutMs)
    {
        var end = Environment.TickCount64 + timeoutMs;
        while (!done())
        {
            if (Environment.TickCount64 > end) return false;
            while (PeekMessageW(out var message, 0, 0, 0, 1)) { TranslateMessage(message); DispatchMessageW(message); }
            Thread.Sleep(10);
        }
        return true;
    }

    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Error)]
    private static partial int SHCreateItemFromParsingName(string path, nint bindContext, in Guid iid, out IShellItem item);

    /// <summary>Finds the Recycle Bin's own entry for a deleted file. Only that entry can be restored properly.</summary>
    public static IShellItem? RecycleBinEntry(string recycledPath)
    {
        var bin = Item("shell:RecycleBinFolder").Bind<IEnumShellItems>(
            new Guid("94f60519-2850-4924-aa5a-d15e84868039"), new Guid("70629033-e363-4a28-a567-0db78006e6d7"));
        while (bin.Next(1, out var item, out var fetched) == 0 && fetched == 1)
            if (string.Equals(item!.Name(), recycledPath, StringComparison.OrdinalIgnoreCase)) return item;
        return null;
    }

    [LibraryImport("ole32")] public static partial int OleInitialize(nint reserved);
    [LibraryImport("ole32")] public static partial void OleUninitialize();
    [LibraryImport("ole32")] public static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint result);
    [LibraryImport("ole32")] public static partial int OleSetClipboard(nint dataObject);
    [LibraryImport("ole32")] public static partial int OleGetClipboard(out nint dataObject);
    [LibraryImport("ole32")] public static partial int OleFlushClipboard();
    [LibraryImport("ole32")] public static partial void ReleaseStgMedium(ref StgMedium medium);
    [LibraryImport("ole32")] public static partial int DoDragDrop(nint dataObject, IDropSource source, uint allowed, out uint effect);
    [LibraryImport("ole32")] public static partial int RegisterDragDrop(nint window, IDropTarget target);
    [LibraryImport("ole32")] public static partial int RevokeDragDrop(nint window);
    [LibraryImport("shell32")] public static unsafe partial uint DragQueryFileW(nint drop, uint index, char* buffer, uint length);
    [LibraryImport("kernel32")] public static partial nint GlobalAlloc(uint flags, nuint bytes);
    [LibraryImport("kernel32")] public static partial nint GlobalLock(nint memory);
    [LibraryImport("kernel32")] public static partial int GlobalUnlock(nint memory);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial uint RegisterClipboardFormatW(string name);
    [LibraryImport("user32")] public static partial int CountClipboardFormats();
    [LibraryImport("user32")] public static partial nint CreatePopupMenu();
    [LibraryImport("user32")] public static partial int DestroyMenu(nint menu);
    [LibraryImport("user32")] public static partial int GetMenuItemCount(nint menu);
    [LibraryImport("user32")] public static partial int GetMenuItemInfoW(nint menu, uint item, int byPosition, ref MenuItemInfo info);
    [LibraryImport("user32")] public static partial int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint window, nint parameters);
    [LibraryImport("user32")] public static partial int GetCursorPos(out long point);
    [LibraryImport("user32")] public static partial nint WindowFromPoint(long point);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowExW(uint exStyle, string cls, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint module, nint parameter);
    [LibraryImport("user32")] public static partial int DestroyWindow(nint window);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial nint FindWindowExW(nint parent, nint after, string? cls, string? title);
    [LibraryImport("user32")] public static partial uint GetWindowThreadProcessId(nint window, out uint process);
    [LibraryImport("user32")] public static partial int IsWindowVisible(nint window);
    [LibraryImport("user32")] public static unsafe partial int GetWindowTextW(nint window, char* text, int length);
    [LibraryImport("user32")] public static unsafe partial int GetClassNameW(nint window, char* text, int length);
    [LibraryImport("user32")] public static partial int PostMessageW(nint window, uint message, nint wParam, nint lParam);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool PeekMessageW(out Message message, nint window, uint first, uint last, uint remove);
    [LibraryImport("user32")] private static partial int TranslateMessage(in Message message);
    [LibraryImport("user32")] private static partial nint DispatchMessageW(in Message message);
    [LibraryImport("comctl32")] public static unsafe partial int SetWindowSubclass(nint window, delegate* unmanaged<nint, uint, nint, nint, nuint, nuint, nint> proc, nuint id, nuint data);
    [LibraryImport("comctl32")] public static unsafe partial int RemoveWindowSubclass(nint window, delegate* unmanaged<nint, uint, nint, nint, nuint, nuint, nint> proc, nuint id);
    [LibraryImport("comctl32")] public static partial nint DefSubclassProc(nint window, uint message, nint wParam, nint lParam);
}
