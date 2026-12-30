using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Fex.App.Appearance;
using Fex.App.Startup;
using Fex.App.Updates;
using Fex.App.Windows;
using Fex.Core.Settings;
using Fex.Windows.Navigation;
using Velopack.Locators;

namespace Fex.App;

public sealed partial class App : Application
{
    private AppServices? _services;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Palette.Start(this);
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            Start(desktop);
        base.OnFrameworkInitializationCompleted();
    }

    private void Start(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var folder = Program.Profile.DataFolder;
        new ErrorGuard(folder, message => Dispatcher.UIThread.Post(() => _services?.Windows.ShowError(message))).Start(Dispatcher.UIThread);
        _services = new AppServices(
            ShellServices.ForWindows(Program.Profile.IsInstalled(VelopackLocator.Current)),
            new SettingsStore(folder, KnownFolders.ForQuickAccess),
            folder,
            KnownFolders.Defaults(),
            action => Dispatcher.UIThread.Post(action),
            updater: VelopackUpdater.For(Program.Profile, VelopackLocator.Current));

        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        _services.Windows.PointerPosition = PointerPosition.Get;
        var isEnding = false;
        _services.Windows.LastClosed += () =>
        {
            if (!isEnding)
                desktop.Shutdown();
        };

        _services.Updates.Restarting += () =>
        {
            isEnding = true;
            desktop.Shutdown();
        };

        // Comes before the first window closes when the user signs out or shuts Windows down.
        desktop.ShutdownRequested += (_, _) =>
        {
            isEnding = true;
            _services.Updates.OnWindowsEnding();
            _services.Session.Freeze();
        };
        desktop.Exit += (_, _) => _services.Dispose();

        Open(desktop.Args ?? []);

        // Late enough not to slow down the start, and usually before the first right-click.
        DispatcherTimer.RunOnce(() => _ = _services.Shell.Menu.Prepare(), TimeSpan.FromSeconds(1));
        _services.Updates.Start();
        Program.Instance?.Listen(arguments => Dispatcher.UIThread.Post(() => Open(arguments)));
    }

    /// <summary>Call after the app has ended. Does nothing if there is no update, or if it has to wait.</summary>
    internal void InstallUpdate() => _services?.Updates.InstallAfterExit();

    /// <summary>Opens a window for a start of the app, whether it is the first one or not.</summary>
    private void Open(IReadOnlyList<string> arguments)
    {
        _services?.Windows.Launch(arguments).Activate();
    }
}
