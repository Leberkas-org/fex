using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Fex.Core.Files;
using Fex.Windows.Interop;

namespace Fex.Windows.Files;

/// <summary>Clipboard and dragging out with the shell's own data object, which offers every format Explorer does.</summary>
public sealed partial class FileTransfer : IFileClipboard, IFileDragSource
{
    private const ushort DropFiles = 15;

    // Kept to recognize our own contents later.
    private nint _own;

    private static ushort PreferredEffect { get; } = (ushort)Native.RegisterClipboardFormatW("Preferred DropEffect");

    public bool IsOwn => _own != 0 && Native.OleIsCurrentClipboard(_own) == 0;

    public unsafe void Set(IReadOnlyList<string> paths, bool cut)
    {
        var data = Native.BindItems(paths, Native.DataObjectHandler, Native.DataObjectId);
        var memory = Native.GlobalAlloc(0x42, 4);
        *(uint*)Native.GlobalLock(memory) = (uint)(cut ? FileDropEffects.Move : FileDropEffects.Copy | FileDropEffects.Link);
        _ = Native.GlobalUnlock(memory);

        Marshal.AddRef(data);
        Native.Check(Native.Wrap<IDataObject>(data)
            .SetData(Format(PreferredEffect), new StgMedium { Medium = 1, Handle = memory }, release: 1));
        Native.Check(Native.OleSetClipboard(data));

        Forget();
        _own = data;
    }

    public unsafe ClipboardFiles? Get()
    {
        if (Native.OleGetClipboard(out var pointer) != 0)
            return null;
        var data = Native.Wrap<IDataObject>(pointer);

        if (data.GetData(Format(DropFiles), out var medium) != 0)
            return null;
        string[] paths;
        try
        {
            paths = new string[Native.DragQueryFileW(medium.Handle, uint.MaxValue, null, 0)];
            for (uint i = 0; i < paths.Length; i++)
            {
                var length = Native.DragQueryFileW(medium.Handle, i, null, 0) + 1;
                var buffer = new char[length];
                fixed (char* text = buffer)
                    paths[i] = new string(text, 0, (int)Native.DragQueryFileW(medium.Handle, i, text, length));
            }
        }
        finally
        {
            Native.ReleaseStgMedium(ref medium);
        }

        return new ClipboardFiles(paths, (ReadEffect(data) & FileDropEffects.Move) != 0);
    }

    public void Clear()
    {
        _ = Native.OleSetClipboard(0);
        Forget();
    }

    public FileDropEffects Drag(IReadOnlyList<string> paths)
    {
        var data = Native.BindItems(paths, Native.DataObjectHandler, Native.DataObjectId);
        try
        {
            const uint allowed = (uint)(FileDropEffects.Copy | FileDropEffects.Move | FileDropEffects.Link);
            return Native.DoDragDrop(data, new MouseDropSource(), allowed, out var effect) == MouseDropSource.DropNow
                ? (FileDropEffects)effect
                : FileDropEffects.None;
        }
        finally
        {
            Marshal.Release(data);
        }
    }

    private static unsafe FileDropEffects ReadEffect(IDataObject data)
    {
        if (data.GetData(Format(PreferredEffect), out var medium) != 0)
            return FileDropEffects.Copy;
        try
        {
            var effect = *(uint*)Native.GlobalLock(medium.Handle);
            _ = Native.GlobalUnlock(medium.Handle);
            return (FileDropEffects)effect;
        }
        finally
        {
            Native.ReleaseStgMedium(ref medium);
        }
    }

    private static FormatEtc Format(ushort format) => new() { Format = format, Aspect = 1, Index = -1, Medium = 1 };

    private void Forget()
    {
        if (_own != 0)
            Marshal.Release(_own);
        _own = 0;
    }

    [GeneratedComClass]
    private sealed partial class MouseDropSource : IDropSource
    {
        public const int DropNow = 0x00040100;
        private const int Cancel = 0x00040101, UseDefaultCursors = 0x00040102;
        private const uint AnyButton = 0x1 | 0x2;

        public int QueryContinueDrag(int escapePressed, uint keyState) =>
            escapePressed != 0 ? Cancel : (keyState & AnyButton) == 0 ? DropNow : 0;

        public int GiveFeedback(uint effect) => UseDefaultCursors;
    }
}
