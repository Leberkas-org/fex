using Avalonia;
using Fex.App.Services;

namespace Fex.App;

internal static class Program
{
    internal static SingleInstance? Instance { get; private set; }

    /// <summary>
    /// Names the settings folder and the running instance. Set FEX_PROFILE to run a separate copy for testing.
    /// </summary>
    internal static string Profile { get; } =
        Environment.GetEnvironmentVariable("FEX_PROFILE") is { Length: > 0 } name ? $"fex-{name}" : "fex";

    // Shell interop and drag and drop need a single-threaded apartment.
    [STAThread]
    public static int Main(string[] args)
    {
        // A relative path refers to the folder of the caller, which the running instance does not know.
        if (args is [var path] && !path.Contains(':') && Directory.Exists(path))
            args = [Path.GetFullPath(path)];

        Instance = SingleInstance.Start(Profile, args);
        if (Instance is null)
            return 0;
        using (Instance)
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect();
}
