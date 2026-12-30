using Avalonia;
using Fex.App.Startup;
using Fex.Windows.Settings;
using Velopack;

namespace Fex.App;

internal static class Program
{
    internal static SingleInstance? Instance { get; private set; }

    /// <summary>Set FEX_PROFILE to run a separate copy for testing.</summary>
    internal static AppProfile Profile { get; } = new(Environment.GetEnvironmentVariable("FEX_PROFILE"));

    // Shell interop and drag and drop need a single-threaded apartment.
    [STAThread]
    public static int Main(string[] args)
    {
        // Comes first, because setup and uninstalling start the app with arguments of their own and expect it to end at once.
        // Without the setting, a second start would install an update underneath the open windows.
        VelopackApp.Build()
            .SetAutoApplyOnStartup(false)
            .OnBeforeUninstallFastCallback(_ => new ExplorerKey().Set(false))
            .Run();

        // A relative path refers to the folder of the caller, which the running instance does not know.
        if (args is [var path] && !path.Contains(':') && Directory.Exists(path))
            args = [Path.GetFullPath(path)];

        Instance = SingleInstance.Start(Profile.Name, args);
        if (Instance is null)
            return 0;
        using (Instance)
        {
            var app = BuildAvaloniaApp();
            var result = app.StartWithClassicDesktopLifetime(args);

            // Only now is everything saved. The updater waits for the end of this program.
            (app.Instance as App)?.InstallUpdate();
            return result;
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect();
}
