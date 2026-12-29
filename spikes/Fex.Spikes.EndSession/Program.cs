using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

// Shows what Avalonia reports when Windows ends the session. The end is simulated by sending the same messages to all
// windows of this process, and only to them.
// Runs only on the invisible desktop: python scripts/run-hidden.py 30 <this program> [end|refused|shutdown]
//   end      Windows asks, all agree, and the session ends.
//   refused  Windows asks, but another program refuses, so the session goes on.
//   shutdown Like end, and the app calls Shutdown when its last window closes, as fex does.
internal static class Program
{
    private const uint QueryEndSession = 0x11, EndSession = 0x16;
    private static int _open = 3;
    private static readonly long Start = Environment.TickCount64;

    [STAThread]
    public static int Main(string[] args)
    {
        if (DesktopName() != "fex-hidden")
        {
            Console.WriteLine("Start this with scripts/run-hidden.py.");
            return 2;
        }

        var code = AppBuilder.Configure<Application>().UsePlatformDetect()
            .StartWithClassicDesktopLifetime(args, desktop =>
            {
                // Like fex.
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                desktop.ShutdownRequested += (_, _) => Log("ShutdownRequested");
                desktop.Exit += (_, _) => Log("Exit");
                desktop.Startup += (_, _) => Open(desktop, args.FirstOrDefault() ?? "end");
            });
        Log("Main returns");
        return code;
    }

    private static void Open(IClassicDesktopStyleApplicationLifetime desktop, string mode)
    {
        for (var i = 1; i <= 3; i++)
        {
            var name = $"window {i}";
            var window = new Window { Title = name, Width = 300, Height = 200 };
            window.Closing += (_, e) => Log($"{name} Closing, reason {e.CloseReason}, programmatic {e.IsProgrammatic}");
            window.Closed += (_, _) =>
            {
                Log($"{name} Closed");
                if (--_open > 0 || mode != "shutdown")
                    return;
                try
                {
                    desktop.Shutdown();
                    Log("  Shutdown() returns");
                }
                catch (InvalidOperationException e)
                {
                    Log($"  Shutdown() throws: {e.Message}");
                }
            };
            window.Show();
        }

        DispatcherTimer.RunOnce(() => new Thread(() => End(mode)) { IsBackground = true }.Start(), TimeSpan.FromSeconds(1));
    }

    private static void End(string mode)
    {
        var windows = Windows();
        foreach (var (handle, name) in windows)
            Log($"  query  {name}: {Send(handle, QueryEndSession, 0)}");
        foreach (var (handle, name) in windows)
            Log($"  end    {name}: {Send(handle, EndSession, mode == "refused" ? 0 : 1)}");
        Thread.Sleep(1000);
        Log($"  a second later, windows left: {Windows().Count(w => w.Name.Contains("window", StringComparison.Ordinal))}");
        Environment.Exit(0);
    }

    private static string Send(nint window, uint message, nint ending) =>
        SendMessageTimeoutW(window, message, ending, 0, 0, 5000, out var result) == 0 ? "no answer" : $"{result}";

    /// <summary>All top-level windows of this process, visible or not, as Windows asks them.</summary>
    private static List<(nint Handle, string Name)> Windows()
    {
        var found = new List<(nint, string)>();
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out var process);
            if (process == Environment.ProcessId)
            {
                var (kind, title) = (new char[256], new char[256]);
                found.Add((window, $"{new string(kind, 0, GetClassNameW(window, kind, 256))} '{new string(title, 0, GetWindowTextW(window, title, 256))}'"));
            }

            return true;
        }, 0);
        return found;
    }

    private static void Log(string text)
    {
        lock (typeof(Program))
            Console.WriteLine($"{Environment.TickCount64 - Start,5} {text}");
    }

    private static string DesktopName()
    {
        var name = new char[256];
        GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()), 2, name, 512, out var needed);
        return new string(name, 0, Math.Max(0, needed / 2 - 1));
    }

    private delegate bool WindowFound(nint window, nint parameter);

    [DllImport("user32")] private static extern bool EnumWindows(WindowFound found, nint parameter);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint window, [Out] char[] name, int size);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(nint window, [Out] char[] text, int size);
    [DllImport("user32")] private static extern nint SendMessageTimeoutW(nint window, uint message, nint wParam, nint lParam, uint flags, uint milliseconds, out nint result);
    [DllImport("user32")] private static extern nint GetThreadDesktop(uint thread);
    [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool GetUserObjectInformationW(nint handle, int index, [Out] char[] text, int size, out int needed);
}
