using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Fex.App.Services;
using Fex.Core.Locations;
using Fex.Core.Settings;
using Fex.Windows;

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
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Program.Profile);
        _services = new AppServices(
            ShellServices.ForWindows(),
            new SettingsStore(folder, KnownFolders.ForQuickAccess),
            action => Dispatcher.UIThread.Post(action));

        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        _services.Windows.PointerPosition = PointerPosition.Get;
        _services.Windows.LastClosed += () => desktop.Shutdown();
        desktop.Exit += (_, _) => _services.Dispose();

        Open(desktop.Args ?? []);

        // Late enough not to slow down the start, and usually before the first right-click.
        DispatcherTimer.RunOnce(() => _ = _services.Shell.Menu.Prepare(), TimeSpan.FromSeconds(1));
        Program.Instance?.Listen(arguments => Dispatcher.UIThread.Post(() => Open(arguments)));
    }

    /// <summary>Opens a window for a start of the app, whether it is the first one or not.</summary>
    private void Open(IReadOnlyList<string> arguments)
    {
        if (_services is not { } services)
            return;
        Location location = Location.ThisPc;
        string? error = null;
        if (arguments.Count > 0 && LocationParser.TryParse(arguments[0], out var given, out error))
            location = given;
        var window = services.Windows.Open(location);
        if (error is not null)
            window.Tabs.Active?.ShowError(error);
        window.Activate();
    }
}
