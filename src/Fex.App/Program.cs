using Avalonia;
using Avalonia.Threading;
using Fex.App.Startup;
using Fex.App.Updates;
using Fex.Windows.JumpList;
using Fex.Windows.Startup;
using Velopack;
using Velopack.Locators;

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
            .OnAfterInstallFastCallback(_ => SetupSteps.Run(() => new CommandPath().Add()))
            .OnBeforeUninstallFastCallback(_ => SetupSteps.Run(
                () => new CommandPath().Remove(),
                () => new TaskbarJumpList(VelopackLocator.Current.AppUserModelId).Delete()))
            .Run();

        // A relative path refers to the folder of the caller, which the running instance does not know.
        if (args is [var path] && !path.Contains(':') && Directory.Exists(path))
            args = [Path.GetFullPath(path)];

        Instance = SingleInstance.Start(Profile.Name, args);
        if (Instance is null)
            return 0;
        using (Instance)
        {
            // The dispatcher is only touched when something is posted, because the first thread to do so becomes the UI thread.
            var host = AppHost.Start(
                new DataFolder(Profile.DataFolder),
                VelopackUpdater.For(Profile, VelopackLocator.Current), Profile.JumpList(VelopackLocator.Current), action => Dispatcher.UIThread.Post(action));
            var app = AppBuilder.Configure(() => new App { Host = host }).UsePlatformDetect();
            var result = app.StartWithClassicDesktopLifetime(args);

            // Only now is everything saved. The updater waits for the end of this program.
            (app.Instance as App)?.InstallUpdate();
            return result;
        }
    }
}
