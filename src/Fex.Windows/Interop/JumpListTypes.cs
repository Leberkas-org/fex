using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Fex.Windows.Interop;

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("6332debf-87b5-4670-90c0-5e57b408a49e")]
internal partial interface ICustomDestinationList
{
    void SetAppID(string id);
    void BeginList(out uint slots, in Guid iid, out IObjectArray removed);
    [PreserveSig] int AppendCategory(string name, IObjectArray items);
    void AppendKnownCategory(int category);
    void AddUserTasks(IObjectArray items);
    void CommitList();
    void GetRemovedDestinations(in Guid iid, out IObjectArray removed);
    void DeleteList(string? id);
    void AbortList();
}

[GeneratedComInterface, Guid("92ca9dcd-5622-4bba-a805-5e9f541bd8c9")]
internal partial interface IObjectArray
{
    uint GetCount();
    void GetAt(uint index, in Guid iid, out IShellLink item);
}

[GeneratedComInterface, Guid("5632b1a4-e38a-400a-928a-d4cd63230295")]
internal partial interface IObjectCollection : IObjectArray
{
    void AddObject(IShellLink item);
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("000214f9-0000-0000-c000-000000000046")]
internal unsafe partial interface IShellLink
{
    void GetPath(char* path, int length, nint data, uint flags);
    nint GetIDList();
    void SetIDList(nint pidl);
    void GetDescription(char* text, int length);
    void SetDescription(string text);
    void GetWorkingDirectory(char* path, int length);
    void SetWorkingDirectory(string path);
    void GetArguments(char* text, int length);
    void SetArguments(string text);
    ushort GetHotkey();
    void SetHotkey(ushort key);
    int GetShowCmd();
    void SetShowCmd(int command);
    void GetIconLocation(char* path, int length, out int index);
    void SetIconLocation(string path, int index);
    void SetRelativePath(string path, uint reserved);
    void Resolve(nint window, uint flags);
    void SetPath(string path);
}

[GeneratedComInterface, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99")]
internal partial interface IPropertyStore
{
    uint GetCount();
    void GetAt(uint index, out PropertyKey key);
    void GetValue(in PropertyKey key, out PropertyText value);
    void SetValue(in PropertyKey key, in PropertyText value);
    void Commit();
}

[StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey { public Guid Group; public uint Id; }

/// <summary>A PROPVARIANT that holds a text.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PropertyText { public ushort Type; public ushort Reserved1, Reserved2, Reserved3; public nint Text; public nint Unused; }

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct StockIconInfo
{
    public int Size; public nint Icon; public int SystemIndex; public int Index; public fixed char Path[260];
}
