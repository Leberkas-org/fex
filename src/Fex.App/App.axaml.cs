using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Fex.App.Appearance;
using Fex.App.Startup;
using Fex.App.Updates;
using Fex.App.Windows;
using Fex.Core.ContextMenu;
using Fex.Core.JumpList;
using Fex.Core.Sessions;
using Microsoft.Extensions.DependencyInjection;

namespace Fex.App;

public sealed partial class App : Application
{
    private WindowManager? _windows;
    private AppUpdates? _updates;

    /// <summary>Null in tests, which start the parts they need themselves.</summary>
    internal AppHost? Host { get; init; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Palette.Start(this);
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && Host is not null)
            Start(desktop, Host);
        base.OnFrameworkInitializationCompleted();
    }

    private void Start(IClassicDesktopStyleApplicationLifetime desktop, AppHost host)
    {
        var guard = new ErrorGuard(Program.Profile.DataFolder, message => Dispatcher.UIThread.Post(() => _windows?.ShowError(message)));
        guard.Start(Dispatcher.UIThread);
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        IServiceProvider services;
        try
        {
            services = host.WaitForStart();
        }
        catch (Exception e)
        {
            // Without a window, the user would only see that nothing happens.
            guard.Write(e);
            var message = new ChoiceWindow("fex could not start.", [e.Message, $"The details are in {guard.File}"], ["Close"])
            {
                ShowInTaskbar = true, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            };
            message.Closed += (_, _) => desktop.Shutdown(1);
            message.Show();
            return;
        }

        var session = services.GetRequiredService<SessionStore>();
        _windows = services.GetRequiredService<WindowManager>();
        _updates = services.GetRequiredService<AppUpdates>();
        _windows.PointerPosition = PointerPosition.Get;
        var isEnding = false;
        _windows.LastClosed += () =>
        {
            if (!isEnding)
                desktop.Shutdown();
        };

        _updates.Restarting += () =>
        {
            isEnding = true;
            desktop.Shutdown();
        };

        // Comes before the first window closes when the user signs out or shuts Windows down.
        desktop.ShutdownRequested += (_, _) =>
        {
            isEnding = true;
            _updates.OnWindowsEnding();
            session.Freeze();
        };
        desktop.Exit += (_, _) => host.Stop();

        Open(desktop.Args ?? []);

        // Late enough not to slow down the start, and usually before the first right-click.
        DispatcherTimer.RunOnce(
            () =>
            {
                _ = services.GetRequiredService<IShellMenu>().Prepare();
                services.GetService<JumpListUpdates>()?.Start();
            },
            TimeSpan.FromSeconds(1));
        _updates.Start();
        Program.Instance?.Listen(arguments => Dispatcher.UIThread.Post(() => Open(arguments)));
    }

    /// <summary>Call after the app has ended. Does nothing if there is no update, or if it has to wait.</summary>
    internal void InstallUpdate() => _updates?.InstallAfterExit();

    /// <summary>Opens a window for a start of the app, whether it is the first one or not.</summary>
    private void Open(IReadOnlyList<string> arguments)
    {
        _windows?.Launch(arguments).Activate();
    }
}
