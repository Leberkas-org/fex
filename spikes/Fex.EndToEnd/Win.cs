using System.Runtime.InteropServices;
using System.Text;

namespace Fex.EndToEnd;

/// <summary>Input and windows of the desktop this program runs on.</summary>
internal static partial class Win
{
    public const int Control = 0x11, Shift = 0x10, Alt = 0x12;
    public const uint Close = 0x10, NcHitTest = 0x84, CancelMode = 0x1F;

    private delegate bool Found(nint window, nint data);

    [DllImport("user32")] private static extern nint GetThreadDesktop(uint thread);
    [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
    [DllImport("user32")] private static extern bool EnumDesktopWindows(nint desktop, Found found, nint data);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint window, StringBuilder text, int size);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(nint window, StringBuilder text, int size);
    [DllImport("user32")] public static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32")] public static extern nint SendMessageW(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32")] private static extern nint SendMessageTimeoutW(nint window, uint message, nint wParam, nint lParam, uint flags, uint milliseconds, out nint result);
    [DllImport("user32", SetLastError = true)] private static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("user32")] private static extern bool PeekMessageW(byte[] message, nint window, uint first, uint last, uint remove);
    [DllImport("user32")] private static extern bool SetKeyboardState(byte[] state);
    [DllImport("user32")] private static extern uint MapVirtualKeyW(uint code, uint type);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool GetUserObjectInformationW(nint handle, int index, StringBuilder text, int size, out int needed);

    [DllImport("user32")] private static extern bool GetWindowPlacement(nint window, int[] placement);
    [DllImport("user32")] public static extern bool ShowWindow(nint window, int command);
    [DllImport("user32")] public static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    /// <summary>The state (1 normal, 2 minimized, 3 maximized) and the bounds in the normal state.</summary>
    public static string PlacementOf(nint window)
    {
        var placement = new int[11];
        placement[0] = 44;
        GetWindowPlacement(window, placement);
        return $"state {placement[2]} at {string.Join(' ', placement[7..])}";
    }

    /// <summary>Sends what Windows sends to all windows of a process when the user signs out.</summary>
    public static void EndSession(uint process)
    {
        foreach (var message in new uint[] { 0x11, 0x16 })
        {
            var windows = new List<nint>();
            EnumDesktopWindows(GetThreadDesktop(GetCurrentThreadId()), (window, _) =>
            {
                GetWindowThreadProcessId(window, out var owner);
                if (owner == process)
                    windows.Add(window);
                return true;
            }, 0);
            foreach (var window in windows)
                SendMessageTimeoutW(window, message, message == 0x16 ? 1 : 0, 0, 0, 5000, out _);
        }
    }

    public static string DesktopName()
    {
        var text = new StringBuilder(256);
        GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()), 2, text, 512, out _);
        return text.ToString();
    }

    public sealed record Window(nint Handle, uint Process, string Class, string Title);

    public static List<Window> Windows()
    {
        var all = new List<Window>();
        EnumDesktopWindows(GetThreadDesktop(GetCurrentThreadId()), (window, _) =>
        {
            if (!IsWindowVisible(window))
                return true;
            GetWindowThreadProcessId(window, out var process);
            var (name, title) = (new StringBuilder(256), new StringBuilder(256));
            GetClassNameW(window, name, 256);
            GetWindowTextW(window, title, 256);
            all.Add(new Window(window, process, name.ToString(), title.ToString()));
            return true;
        }, 0);
        return all;
    }

    /// <summary>Presses a key with modifiers in a window that need not have the focus.</summary>
    public static void Press(nint window, int key, params int[] modifiers)
    {
        var target = GetWindowThreadProcessId(window, out _);
        var own = GetCurrentThreadId();

        // Only threads with a message queue can share their keyboard state, and asking for messages creates one.
        PeekMessageW(new byte[64], 0, 0, 0, 0);
        if (!AttachThreadInput(own, target, true))
            throw new System.ComponentModel.Win32Exception();
        var state = new byte[256];
        foreach (var modifier in modifiers)
        {
            // Avalonia asks for the left and right keys, which follow the common ones in pairs.
            state[modifier] = state[0xA0 + (modifier - Shift) * 2] = 0x80;
        }

        SetKeyboardState(state);
        var isExtended = key is >= 0x21 and <= 0x2E ? 1 << 24 : 0;
        var code = (nint)(1 | (int)MapVirtualKeyW((uint)key, 0) << 16 | isExtended);
        var isSystem = modifiers.Contains(Alt);
        SendMessageW(window, isSystem ? 0x104u : 0x100u, key, isSystem ? code | 1 << 29 : code);
        SendMessageW(window, isSystem ? 0x105u : 0x101u, key, code | unchecked((int)0xC0000000));
        SetKeyboardState(new byte[256]);
        AttachThreadInput(own, target, false);
    }

    public static void Type(nint window, string text)
    {
        foreach (var c in text)
            SendMessageW(window, 0x102, c, 1);
    }

    [DllImport("user32")] private static extern int GetMenuItemCount(nint menu);
    [DllImport("user32")] private static extern uint GetMenuState(nint menu, uint position, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetMenuStringW(nint menu, uint position, StringBuilder text, int size, uint flags);
    [DllImport("user32")] private static extern bool GetGUIThreadInfo(uint thread, uint[] info);

    /// <summary>The entries that the arrow keys go through, without the marks of the underlined letters.</summary>
    public static List<(string Text, bool IsHighlighted)> Entries(nint menuWindow)
    {
        const uint getMenu = 0x1E1, byPosition = 0x400, highlighted = 0x80, separator = 0x800;
        var menu = SendMessageW(menuWindow, getMenu, 0, 0);
        var entries = new List<(string, bool)>();
        for (var i = 0u; i < GetMenuItemCount(menu); i++)
        {
            var state = GetMenuState(menu, i, byPosition);
            if ((state & separator) != 0)
                continue;
            var text = new StringBuilder(256);
            GetMenuStringW(menu, i, text, 256, byPosition);
            entries.Add((text.ToString().Replace("&", "", StringComparison.Ordinal), (state & highlighted) != 0));
        }

        return entries;
    }

    /// <summary>Presses a key in the focused control of another window of the app, such as a dialog.</summary>
    public static void PressFocused(nint window, int key)
    {
        // The size, the flags and then the handles for the active and the focused window.
        var info = new uint[18];
        info[0] = 72;
        GetGUIThreadInfo(GetWindowThreadProcessId(window, out _), info);
        var focused = (nint)(info[4] | (long)info[5] << 32);
        PostMessageW(focused == 0 ? window : focused, 0x100, key, 1);
    }

    public static string TitleOf(nint window)
    {
        var title = new StringBuilder(256);
        GetWindowTextW(window, title, 256);
        return title.ToString();
    }

    /// <summary>How long the thread of the window takes to answer. This is how long input would have to wait.</summary>
    public static double Delay(nint window)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        SendMessageTimeoutW(window, 0, 0, 0, 0, 10_000, out _);
        return System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }
}
