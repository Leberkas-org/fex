using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Fex.Spikes.Shell;

[GeneratedComClass]
internal sealed partial class DropSource(Func<uint, bool, int> decide) : IDropSource
{
    public const int Drop = 0x00040100, Cancel = 0x00040101, UseDefaultCursors = 0x00040102;

    /// <summary>Drops when the left button is released, like Explorer.</summary>
    public static DropSource Mouse() => new((keys, escape) => escape ? Cancel : (keys & 1) == 0 ? Drop : 0);

    public int QueryContinueDrag(int escapePressed, uint keyState) => decide(keyState, escapePressed != 0);
    public int GiveFeedback(uint effect) => UseDefaultCursors;
}

internal static class Transfer
{
    private const ushort HDrop = 15;
    public const uint Copy = 1, Move = 2;

    public static nint ShellDataObject(string file)
    {
        Native.Item(file).BindToHandler(0, Native.DataObjectHandler, Native.DataObjectId, out var pointer);
        return pointer;
    }

    private static FormatEtc Format(ushort format) => new() { Format = format, Aspect = 1, Index = -1, Medium = 1 };
    private static ushort EffectFormat => (ushort)Native.RegisterClipboardFormatW("Preferred DropEffect");

    public static unsafe string[] Files(IDataObject data)
    {
        if (data.GetData(Format(HDrop), out var medium) != 0) return [];
        try
        {
            var files = new string[Native.DragQueryFileW(medium.Handle, uint.MaxValue, null, 0)];
            var buffer = stackalloc char[1024];
            for (uint i = 0; i < files.Length; i++) files[i] = new string(buffer, 0, (int)Native.DragQueryFileW(medium.Handle, i, buffer, 1024));
            return files;
        }
        finally { Native.ReleaseStgMedium(ref medium); }
    }

    public static unsafe uint? PreferredEffect(IDataObject data)
    {
        if (data.GetData(Format(EffectFormat), out var medium) != 0) return null;
        try
        {
            var value = *(uint*)Native.GlobalLock(medium.Handle);
            Native.GlobalUnlock(medium.Handle);
            return value;
        }
        finally { Native.ReleaseStgMedium(ref medium); }
    }

    public static unsafe void SetClipboard(string file, uint effect)
    {
        var pointer = ShellDataObject(file);
        var memory = Native.GlobalAlloc(0x42, 4);
        *(uint*)Native.GlobalLock(memory) = effect;
        Native.GlobalUnlock(memory);
        Marshal.AddRef(pointer);
        Native.Check(Native.Wrap<IDataObject>(pointer).SetData(Format(EffectFormat), new StgMedium { Medium = 1, Handle = memory }, 1));
        Native.Check(Native.OleSetClipboard(pointer));
        Marshal.Release(pointer);
    }

    public static IDataObject GetClipboard()
    {
        Native.Check(Native.OleGetClipboard(out var pointer));
        return Native.Wrap<IDataObject>(pointer);
    }

    /// <summary>Drops through the folder's own shell drop target, which is what Explorer uses.</summary>
    public static void CheckDrop(string root, Checks checks) => Native.RunSta(() =>
    {
        var source = Directory.CreateDirectory(Path.Combine(root, "drag-source")).FullName;
        var target = Directory.CreateDirectory(Path.Combine(root, "drag-target")).FullName;
        var file = Path.Combine(source, "drag.txt");
        File.WriteAllText(file, "drag");

        var data = ShellDataObject(file);
        var drop = Native.Item(target).Bind<IDropTarget>(Native.UiObject, Native.DropTargetId);
        uint effect = Copy | Move;
        Native.Check(drop.DragEnter(data, 1, 0, ref effect));
        checks.That($"shell offers move on the same drive (effect {effect})", effect == Move);
        effect = Copy | Move;
        Native.Check(drop.DragOver(1 | 8, 0, ref effect));
        checks.That($"Ctrl switches to copy (effect {effect})", effect == Copy);
        effect = Copy | Move;
        Native.Check(drop.Drop(data, 8, 0, ref effect));
        checks.That("shell folder accepts our data object", Native.PumpUntil(() => File.Exists(Path.Combine(target, "drag.txt")), 5000));

        Marshal.Release(data);
    });

    /// <summary>Uses the real clipboard. Refuses to run while it holds something, because that could not be restored.</summary>
    public static void CheckClipboard(string root, Checks checks) => Native.RunSta(() =>
    {
        if (Native.CountClipboardFormats() > 0)
        {
            Console.WriteLine("SKIPPED clipboard checks: the clipboard is not empty");
            checks.Skipped = true;
            return;
        }

        var source = Directory.CreateDirectory(Path.Combine(root, "clip-source")).FullName;
        var target = Directory.CreateDirectory(Path.Combine(root, "clip-target")).FullName;
        var file = Path.Combine(source, "clip.txt");
        File.WriteAllText(file, "clip");

        SetClipboard(file, Copy);
        Menus.InvokeVerb(Menus.ForBackground(target), "paste", target);
        checks.That("shell pastes a copy from us", Native.PumpUntil(() => File.Exists(Path.Combine(target, "clip.txt")), 5000) && File.Exists(file));

        File.Delete(Path.Combine(target, "clip.txt"));
        SetClipboard(file, Move);
        Menus.InvokeVerb(Menus.ForBackground(target), "paste", target);
        checks.That("shell moves a file we cut", Native.PumpUntil(() => File.Exists(Path.Combine(target, "clip.txt")) && !File.Exists(file), 5000));

        var moved = Path.Combine(target, "clip.txt");
        Menus.InvokeVerb(Menus.ForItem(moved), "cut", target);
        var data = GetClipboard();
        checks.That("we read a file cut by the shell", Files(data) is [{ } f] && f == moved && (PreferredEffect(data) & Move) != 0);
        Native.OleSetClipboard(0);
    });
}
