using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Fex.Windows.Interop;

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

/// <summary>Gives icons and thumbnails of any size.</summary>
[GeneratedComInterface, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
internal partial interface IShellItemImageFactory
{
    [PreserveSig] int GetImage(long size, uint flags, out nint bitmap);
}

[GeneratedComInterface, Guid("b63ea76d-1f85-456f-a19c-48159efa858b")]
internal partial interface IShellItemArray
{
    void BindToHandler(nint bindContext, in Guid handler, in Guid iid, out nint result);
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ShellFileInfo
{
    public nint Icon; public int IconIndex; public uint Attributes; public fixed char DisplayName[260]; public fixed char TypeName[80];
}

[StructLayout(LayoutKind.Sequential)]
internal struct BitmapHeader
{
    public int Size; public int Width; public int Height; public ushort Planes; public ushort BitCount; public uint Compression;
    public uint ImageSize; public int XPerMeter; public int YPerMeter; public uint ColorsUsed; public uint ColorsImportant;
}

[StructLayout(LayoutKind.Sequential)]
internal struct GdiBitmap
{
    public int Type; public int Width; public int Height; public int Stride; public ushort Planes; public ushort BitsPerPixel; public nint Bits;
}
