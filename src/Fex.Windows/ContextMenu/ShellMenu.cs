using System.Runtime.InteropServices;
using Fex.Core.ContextMenu;
using Fex.Core.Navigation;
using Fex.Core.Programs;
using Fex.Windows.Interop;

namespace Fex.Windows.ContextMenu;

/// <summary>The classic Windows right-click menu, including entries of installed programs.</summary>
public sealed class ShellMenu : IShellMenu, IShellLauncher
{
    private const uint FirstId = 1, LastId = 0x7FFF;

    /// <summary>The app's own entry, outside of the range Windows may use.</summary>
    internal const uint PinId = LastId + 1;

    private const uint CanRename = 0x10, ExtendedVerbs = 0x100;
    private const uint DrawItem = 0x2B, MeasureItem = 0x2C, InitMenuPopup = 0x117, MenuChar = 0x120;
    private const int NoAssociation = 1155, Cancelled = 1223;

    /// <summary>Usually it takes less than a tenth of a second, and about half a second for the first menu.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);

    private static readonly MenuThread Extensions = new();

    // A classic menu is modal, so there is only one at a time.
    private static IContextMenu? _open;

    private bool _used;

    /// <param name="Handle">Has to be destroyed.</param>
    private sealed record Built(nint Handle, IContextMenu Menu);

    public Task<ShellMenuCommand> ShowForItems(IReadOnlyList<string> paths, MenuRequest request) =>
        Show(() => ForItems(paths), Path.GetDirectoryName(paths[0]) ?? paths[0], isBackground: false, request);

    public Task<ShellMenuCommand> ShowForBackground(FolderLocation folder, MenuRequest request) =>
        Show(() => ForBackground(folder, request.Window), folder.Path, isBackground: true, request);

    /// <remarks>
    /// The first menu of a process takes several times as long as later ones, because Windows then loads the extensions of
    /// all installed programs. Any file and folder will do for that, as most extensions register for all of them.
    /// </remarks>
    public Task Prepare()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return Task.WhenAll(
            Build(() => ForItems([Path.Combine(windows, "win.ini")])),
            Build(() => ForItems([windows])),
            Build(() => ForBackground((FolderLocation)LocationParser.FromPath(windows)!, 0)));

        Task Build(Func<IContextMenu> create) => Extensions.Run(() =>
        {
            // Somebody already waits for a real menu.
            if (_used)
                return false;
            try
            {
                _ = Native.DestroyMenu(BuildMenu(create, extended: false, PinEntry.None).Handle);
            }
            catch (Exception e) when (e is COMException or IOException or InvalidCastException)
            {
                // The real menu will report it.
            }

            return true;
        });
    }

    public Task<string?> OpenWebsite(Uri address)
    {
        if (!address.IsAbsoluteUri || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("Only websites can be opened.", nameof(address));
        return Open(address.AbsoluteUri);
    }

    public Task<string?> Open(string path) => ShellThread.Run("fex open", () =>
    {
        try
        {
            Start(path, null);
        }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == NoAssociation)
        {
            try
            {
                Start(path, "openas");
            }
            catch (System.ComponentModel.Win32Exception inner)
            {
                return inner.NativeErrorCode == Cancelled ? null : inner.Message;
            }
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            return e.NativeErrorCode == Cancelled ? null : e.Message;
        }

        return (string?)null;
    });

    public async Task ShowProperties(IReadOnlyList<string> paths, nint window)
    {
        var (inTime, _) = await Extensions.TryRun(() =>
        {
            var verb = Marshal.StringToHGlobalAnsi("properties");
            var wideVerb = Marshal.StringToHGlobalUni("properties");
            try
            {
                Invoke(ForItems(paths), verb, wideVerb, window, Path.GetDirectoryName(paths[0]) ?? paths[0]);
            }
            finally
            {
                Marshal.FreeHGlobal(verb);
                Marshal.FreeHGlobal(wideVerb);
            }

            return true;
        }, Limit);
        if (!inTime)
            throw NotResponding();
    }

    private static TimeoutException NotResponding() => new("An installed program that adds to it is not responding.");

    private static void Start(string path, string? verb) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path)
        {
            UseShellExecute = true,
            Verb = verb ?? "",
            WorkingDirectory = Path.GetDirectoryName(path) ?? "",
        })?.Dispose();

    internal static IContextMenu ForItems(IReadOnlyList<string> paths) =>
        Native.Wrap<IContextMenu>(Native.BindItems(paths, Native.UiObject, Native.ContextMenuId));

    internal static IContextMenu ForBackground(FolderLocation folder, nint window)
    {
        var shellFolder = Native.Item(folder.Path).Bind<IShellFolder>(Native.FolderObject, Native.ShellFolderId);
        shellFolder.CreateViewObject(window, Native.ContextMenuId, out var pointer);
        return Native.Wrap<IContextMenu>(pointer);
    }

    internal static void Fill(nint handle, IContextMenu menu, bool extended, PinEntry pin)
    {
        var result = menu.QueryContextMenu(handle, 0, FirstId, LastId, CanRename | (extended ? ExtendedVerbs : 0));
        Native.Check(result < 0 ? result : 0);
        SetPinEntry(handle, id => VerbOf(menu, id), pin);
    }

    /// <summary>Puts the app's entry in place of the Windows one, which would change Windows Explorer's pins.</summary>
    internal static void SetPinEntry(nint handle, Func<uint, string?> verbOf, PinEntry pin)
    {
        const uint byPosition = 0x400, separator = 0x800;
        var position = Native.GetMenuItemCount(handle) - 1;
        while (position >= 0 && !IsWindowsPin(Native.GetMenuItemID(handle, position)))
            position--;

        var replaces = position >= 0;
        if (replaces)
            _ = Native.DeleteMenu(handle, (uint)position, byPosition);
        if (pin == PinEntry.None)
            return;

        // Folder backgrounds have no Windows entry. There it gets its own group above the last entry, Properties.
        if (!replaces)
        {
            position = Math.Max(0, Native.GetMenuItemCount(handle) - 1);
            _ = Native.InsertMenuW(handle, (uint)position, byPosition | separator, 0, null);
        }

        _ = Native.InsertMenuW(handle, (uint)position, byPosition, PinId, PinText(pin));

        // Separators have the identifier 0 and submenus the highest one.
        bool IsWindowsPin(uint id) =>
            id is >= FirstId and <= LastId && verbOf(id)?.ToLowerInvariant() is "pintohome" or "unpinfromhome";
    }

    private static Built BuildMenu(Func<IContextMenu> create, bool extended, PinEntry pin)
    {
        var menu = create();
        var handle = Native.CreatePopupMenu();
        try
        {
            Fill(handle, menu, extended, pin);
            return new Built(handle, menu);
        }
        catch
        {
            _ = Native.DestroyMenu(handle);
            throw;
        }
    }

    /// <summary>A menu without Windows and installed programs, for when they do not respond.</summary>
    internal static nint BuildOwnMenu(bool isBackground, PinEntry pin)
    {
        const uint disabled = 0x2, separator = 0x800;
        var handle = Native.CreatePopupMenu();
        Add(0, "An installed program is not responding. Only basic commands are available.", disabled);
        Add(0, null, separator);
        ReadOnlySpan<ShellMenuCommand> commands = isBackground
            ? [ShellMenuCommand.Paste]
            : [ShellMenuCommand.Open, ShellMenuCommand.Cut, ShellMenuCommand.Copy, ShellMenuCommand.Rename, ShellMenuCommand.Delete];
        foreach (var command in commands)
            Add(PinId + (uint)command, command.ToString(), 0);
        if (pin != PinEntry.None)
            Add(PinId, PinText(pin), 0);
        return handle;

        void Add(uint id, string? text, uint flags) =>
            _ = Native.InsertMenuW(handle, uint.MaxValue, 0x400 | flags, id, text);
    }

    private static string PinText(PinEntry pin) => pin == PinEntry.Pin ? "Pin to Quick access" : "Unpin from Quick access";

    private async Task<ShellMenuCommand> Show(Func<IContextMenu> create, string folder, bool isBackground, MenuRequest request)
    {
        _used = true;
        var front = Native.GetForegroundWindow();
        _ = Native.GetCursorPos(out var pointer);
        var at = request.At ?? ((int)pointer, (int)(pointer >> 32));

        var (_, built) = await Extensions.TryRun(
            () => BuildMenu(create, request.Extended, request.Pin), Limit, late => _ = Native.DestroyMenu(late.Handle));
        var handle = built?.Handle ?? BuildOwnMenu(isBackground, request.Pin);

        // The app stayed usable in the meantime, so the user may have moved on.
        var id = request.StillWanted() && Native.GetForegroundWindow() == front ? Track(handle, built?.Menu, request.Window, at) : 0;
        if (built is null || id is 0 or PinId)
        {
            _ = Native.DestroyMenu(handle);
            return id switch
            {
                0 => ShellMenuCommand.None,
                PinId => ShellMenuCommand.Pin,
                _ => (ShellMenuCommand)(id - PinId),
            };
        }

        var (inTime, command) = await Extensions.TryRun(() => Recognize(VerbOf(built.Menu, id)), Limit);
        if (!inTime)
            throw NotResponding();
        var isForWindows = command is ShellMenuCommand.None or ShellMenuCommand.New;

        // Not waited for, because a command may show dialogs for as long as it likes.
        _ = Extensions.Run(() =>
        {
            if (isForWindows)
                Invoke(built.Menu, (nint)(id - FirstId), (nint)(id - FirstId), request.Window, folder);
            return Native.DestroyMenu(handle);
        });
        return command;
    }

    private static unsafe uint Track(nint handle, IContextMenu? menu, nint window, (int X, int Y) at)
    {
        const uint returnCommand = 0x100, rightButton = 0x2;
        _ = Native.SetWindowSubclass(window, &MenuProc, 1, 0);
        _open = menu;
        try
        {
            return (uint)Native.TrackPopupMenuEx(handle, returnCommand | rightButton, at.X, at.Y, window, 0);
        }
        finally
        {
            _open = null;
            _ = Native.RemoveWindowSubclass(window, &MenuProc, 1);
        }
    }

    internal static ShellMenuCommand Recognize(string? verb) => verb?.ToLowerInvariant() switch
    {
        "open" => ShellMenuCommand.Open,
        "rename" => ShellMenuCommand.Rename,
        "cut" => ShellMenuCommand.Cut,
        "copy" => ShellMenuCommand.Copy,
        "paste" => ShellMenuCommand.Paste,
        "delete" => ShellMenuCommand.Delete,
        "newfolder" => ShellMenuCommand.New,
        // Entries of the New submenu are named after the extension they create.
        ['.', _, ..] => ShellMenuCommand.New,
        _ => ShellMenuCommand.None,
    };

    internal static unsafe string? VerbOf(IContextMenu menu, uint id)
    {
        const uint verbAsUnicode = 4;
        var buffer = stackalloc char[256];
        buffer[0] = '\0';
        return menu.GetCommandString(id - FirstId, verbAsUnicode, 0, (nint)buffer, 255) == 0 && buffer[0] != '\0'
            ? new string(buffer)
            : null;
    }

    private static unsafe void Invoke(IContextMenu menu, nint verb, nint wideVerb, nint window, string folder)
    {
        const uint unicode = 0x4000;
        var directory = Marshal.StringToHGlobalUni(folder);

        // If the app is closed meanwhile, it must not end in the middle of the command.
        Thread.CurrentThread.IsBackground = false;
        try
        {
            _ = menu.InvokeCommand(new InvokeInfo
            {
                Size = sizeof(InvokeInfo),
                Mask = unicode,
                Window = window,
                Verb = verb,
                VerbW = wideVerb,
                DirectoryW = directory,
                Show = 1,
            });
        }
        finally
        {
            Thread.CurrentThread.IsBackground = true;
            Marshal.FreeHGlobal(directory);
        }
    }

    // Extensions fill, measure, draw and navigate their submenus through these messages.
    [UnmanagedCallersOnly]
    private static nint MenuProc(nint window, uint message, nint wParam, nint lParam, nuint id, nuint data)
    {
        if (message is InitMenuPopup or MeasureItem or DrawItem or MenuChar && _open is { } menu
            && Forward(menu, message, wParam, lParam, out var result))
            return message switch { MenuChar => result, InitMenuPopup => 0, _ => 1 };

        return Native.DefSubclassProc(window, message, wParam, lParam);
    }

    private static unsafe bool Forward(IContextMenu menu, uint message, nint wParam, nint lParam, out nint result)
    {
        // Sizes of MEASUREITEMSTRUCT and DRAWITEMSTRUCT. The extension gets a copy, because it may still use it after this
        // method has given up and the original is gone.
        var size = message switch { MeasureItem => 32, DrawItem => 64, _ => 0 };
        var copy = new byte[size];
        if (size > 0)
            Marshal.Copy(lParam, copy, 0, size);
        var (handled, answer) = (false, (nint)0);

        var inTime = Extensions.TryRunBlocking(() =>
        {
            fixed (byte* data = copy)
            {
                var parameter = size > 0 ? (nint)data : lParam;
                handled = menu switch
                {
                    IContextMenu3 three => three.HandleMenuMsg2(message, wParam, parameter, out answer) >= 0,
                    IContextMenu2 two => two.HandleMenuMsg(message, wParam, parameter) >= 0,
                    _ => false,
                };
            }
        }, Limit);

        result = inTime ? answer : 0;
        if (inTime && handled && message == MeasureItem)
            Marshal.Copy(copy, 0, lParam, size);
        return inTime && handled;
    }
}
