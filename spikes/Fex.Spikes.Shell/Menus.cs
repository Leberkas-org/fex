using System.Runtime.InteropServices;

namespace Fex.Spikes.Shell;

internal sealed record MenuEntry(int Depth, uint Id, string Text, string? Verb, bool HasSubMenu);

internal static class Menus
{
    private const uint FirstId = 1, LastId = 0x7FFF, InitMenuPopup = 0x117;

    // The menu whose submenus are being opened. A classic menu is modal, so there is only one per process.
    private static IContextMenu? _active;

    public static IContextMenu ForItem(string path) => ForItem(Native.Item(path));

    public static IContextMenu ForItem(IShellItem item) => item.Bind<IContextMenu>(Native.UiObject, Native.ContextMenuId);

    public static IContextMenu ForBackground(string folder, nint window = 0)
    {
        var shellFolder = Native.Item(folder).Bind<IShellFolder>(Native.FolderObject, Native.ShellFolderId);
        shellFolder.CreateViewObject(window, Native.ContextMenuId, out var pointer);
        return Native.Wrap<IContextMenu>(pointer);
    }

    public static nint Build(IContextMenu menu, bool extended)
    {
        var handle = Native.CreatePopupMenu();
        var result = menu.QueryContextMenu(handle, 0, FirstId, LastId, 0x10u | (extended ? 0x100u : 0));
        Native.Check(result < 0 ? result : 0);
        return handle;
    }

    /// <summary>Lists all entries, asking the extensions to fill their submenus as Windows does when one opens.</summary>
    public static unsafe List<MenuEntry> List(IContextMenu menu, nint handle, int depth = 0)
    {
        var entries = new List<MenuEntry>();
        var text = stackalloc char[256];
        for (uint i = 0; i < Native.GetMenuItemCount(handle); i++)
        {
            var info = new MenuItemInfo { Size = sizeof(MenuItemInfo), Mask = 0x2 | 0x4 | 0x40 | 0x100, Text = (nint)text, Length = 256 };
            if (Native.GetMenuItemInfoW(handle, i, 1, ref info) == 0 || (info.Type & 0x800) != 0) continue;
            var label = info.Length > 0 && (info.Type & 0x100) == 0 ? new string(text, 0, (int)info.Length) : "(owner drawn)";
            entries.Add(new MenuEntry(depth, info.Id, label, info.SubMenu == 0 ? Verb(menu, info.Id) : null, info.SubMenu != 0));
            if (info.SubMenu == 0) continue;
            Forward(menu, InitMenuPopup, info.SubMenu, (nint)i, out _);
            entries.AddRange(List(menu, info.SubMenu, depth + 1));
        }
        return entries;
    }

    private static unsafe string? Verb(IContextMenu menu, uint id)
    {
        if (id is < FirstId or > LastId) return null;
        var buffer = stackalloc char[256];
        buffer[0] = '\0';
        return menu.GetCommandString(id - FirstId, 4, 0, (nint)buffer, 255) == 0 && buffer[0] != 0 ? new string(buffer) : null;
    }

    private static bool Forward(IContextMenu menu, uint message, nint wParam, nint lParam, out nint result)
    {
        result = 0;
        if (menu is IContextMenu3 three) return three.HandleMenuMsg2(message, wParam, lParam, out result) >= 0;
        return menu is IContextMenu2 two && two.HandleMenuMsg(message, wParam, lParam) >= 0;
    }

    public static void Invoke(IContextMenu menu, uint id, string folder, nint window = 0) => Invoke(menu, (nint)(id - FirstId), folder, window);

    public static void InvokeVerb(IContextMenu menu, string verb, string folder)
    {
        var text = Marshal.StringToHGlobalUni(verb);
        var ansi = Marshal.StringToHGlobalAnsi(verb);
        try { Invoke(menu, ansi, folder, 0, text); }
        finally { Marshal.FreeHGlobal(text); Marshal.FreeHGlobal(ansi); }
    }

    private static unsafe void Invoke(IContextMenu menu, nint verb, string folder, nint window, nint verbW = 0)
    {
        var directory = Marshal.StringToHGlobalUni(folder);
        try
        {
            var info = new InvokeInfo
            {
                Size = sizeof(InvokeInfo), Mask = 0x4000, Window = window, Verb = verb,
                VerbW = verbW == 0 ? verb : verbW, DirectoryW = directory, Show = 1,
            };
            Native.Check(menu.InvokeCommand(info));
        }
        finally { Marshal.FreeHGlobal(directory); }
    }

    /// <summary>Shows the real menu at the pointer and runs the chosen command.</summary>
    public static unsafe string Show(IContextMenu menu, nint window, string folder, bool extended)
    {
        var handle = Build(menu, extended);
        Native.GetCursorPos(out var point);
        _active = menu;
        Native.SetWindowSubclass(window, &MenuProc, 1, 0);
        try
        {
            var id = Native.TrackPopupMenuEx(handle, 0x100 | 0x2, (int)point, (int)(point >> 32), window, 0);
            if (id == 0) return "menu closed";
            var verb = Verb(menu, (uint)id);
            Invoke(menu, (uint)id, folder, window);
            return $"ran command {id} ({verb ?? "no verb"})";
        }
        finally
        {
            Native.RemoveWindowSubclass(window, &MenuProc, 1);
            _active = null;
            Native.DestroyMenu(handle);
        }
    }

    // Submenus are filled, measured, drawn and keyed through these messages.
    [UnmanagedCallersOnly]
    private static nint MenuProc(nint window, uint message, nint wParam, nint lParam, nuint id, nuint data)
    {
        if (message is InitMenuPopup or 0x2C or 0x2B or 0x120 && _active is { } menu && Forward(menu, message, wParam, lParam, out var result))
            return message == 0x120 ? result : message == InitMenuPopup ? 0 : 1;
        return Native.DefSubclassProc(window, message, wParam, lParam);
    }

    public static void Check(string root, Checks checks) => Native.RunSta(() =>
    {
        var file = Path.Combine(root, "menu.txt");
        File.WriteAllText(file, "menu");
        foreach (var (name, menu) in new[] { ("file", ForItem(file)), ("background", ForBackground(root)) })
        {
            var handle = Build(menu, extended: false);
            var entries = List(menu, handle);
            Console.WriteLine($"--- {name} menu");
            foreach (var e in entries) Console.WriteLine($"{new string(' ', 2 + e.Depth * 4)}{e.Text}  [{e.Verb}] #{e.Id}");
            checks.That($"{name} menu has entries and filled submenus", entries.Count > 5 && entries.Any(e => e.Depth == 1));
            Native.DestroyMenu(handle);
        }

        foreach (var (name, path) in new[] { ("file", file), ("folder", root) })
        {
            var normal = Top(ForItem(path), false);
            var extra = Top(ForItem(path), true).Except(normal).ToArray();
            Console.WriteLine($"INFO only with Shift for a {name}: {string.Join(", ", extra)}");
            if (name == "folder") checks.That("Shift adds entries", extra.Length > 0);
        }

        // Runs commands that only write into the temporary folder.
        RunEntry(ForItem(file), e => e.Verb == "SevenZipCompressToZip", root);
        checks.That("third-party command runs (7-Zip)", Native.PumpUntil(() => File.Exists(Path.Combine(root, "menu.zip")), 8000));
        var other = Path.Combine(root, "sendto.txt");
        File.WriteAllText(other, "send");
        RunEntry(ForItem(other), e => e.Depth > 0 && e.Text.Contains("zipped"), root);
        checks.That("Send To runs (compressed folder)", Native.PumpUntil(() => IsComplete(Path.Combine(root, "sendto.zip")), 15000));
    });

    private static bool IsComplete(string path)
    {
        try { using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None); return file.Length > 0; }
        catch (IOException) { return false; }
    }

    private static string[] Top(IContextMenu menu, bool extended) =>
        [.. List(menu, Build(menu, extended)).Where(e => e.Depth == 0).Select(e => e.Text)];

    private static void RunEntry(IContextMenu menu, Func<MenuEntry, bool> match, string folder)
    {
        var entry = List(menu, Build(menu, false)).FirstOrDefault(match);
        if (entry is not null) Invoke(menu, entry.Id, folder);
    }
}
