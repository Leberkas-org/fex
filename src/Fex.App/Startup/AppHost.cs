using Fex.App.Claude;
using Fex.App.Files;
using Fex.App.Git;
using Fex.App.JumpList;
using Fex.App.Navigation;
using Fex.App.Previews;
using Fex.App.Programs;
using Fex.App.Settings;
using Fex.App.Solutions;
using Fex.App.StatusBar;
using Fex.App.Tabs;
using Fex.App.Updates;
using Fex.App.Windows;
using Fex.Core.JumpList;
using Fex.Core.Sessions;
using Fex.Core.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Servus.Application.Startup;

namespace Fex.App.Startup;

/// <summary>Where everything lies that the app remembers.</summary>
public sealed record DataFolder(string Path);

/// <summary>Everything all windows of the app share, from the setup containers of the features.</summary>
public sealed class AppHost
{
    private readonly Task _starting;
    private IHost? _host;

    private AppHost(IEnumerable<ISetupContainer> containers)
    {
        // Empty, because the app uses no configuration files, variables or logs of the host.
        var builder = AppBuilder.Create(
            Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { ApplicationName = "fex" }), b => _host = b.Build());
        foreach (var container in containers)
            builder.WithSetup(container);
        var runner = builder.Build();
        _starting = Task.Run(() => runner.StartAsync(CancellationToken.None));
    }

    /// <summary>Starts on another thread, so that the first window can be prepared meanwhile.</summary>
    /// <param name="updater">Null if this copy is not to be updated.</param>
    /// <param name="jumpList">Null if this copy must not change it.</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    /// <param name="replacements">Come last, so that what they add takes the place of the rest. For tests.</param>
    public static AppHost Start(
        DataFolder folder, IUpdater? updater, IJumpList? jumpList, Action<Action> post,
        params IEnumerable<ISetupContainer> replacements) => new(
    [
        new CommonSetup(folder, post),
        new ActorsSetup(),
        new SettingsSetup(),
        new FilesSetup(),
        new NavigationSetup(),
        new TabsSetup(),
        new GitSetup(),
        new SolutionsSetup(),
        new PreviewsSetup(),
        new StatusBarSetup(),
        new ProgramsSetup(),
        new ClaudeSetup(),
        new UpdatesSetup(updater),
        new JumpListSetup(jumpList),
        new WindowsSetup(),
        .. replacements,
    ]);

    /// <summary>Call once, on the UI thread, because many of the services belong to it.</summary>
    /// <exception cref="Exception">The app cannot run.</exception>
    public IServiceProvider WaitForStart()
    {
        _starting.GetAwaiter().GetResult();
        var services = _host!.Services;
        var updates = services.GetRequiredService<AppUpdates>();
        updates.Restarting += services.GetRequiredService<SessionStore>().Freeze;
        services.GetRequiredService<WindowManager>().LastClosed += updates.OnLastWindowClosed;
        services.GetRequiredService<ClaudeTracker>();
        return services;
    }

    /// <summary>
    /// Call on the UI thread, after <see cref="WaitForStart"/>. The order matters: nothing new begins, the windows are
    /// remembered, running work ends, and the settings are saved when nothing can change them any more.
    /// </summary>
    public void Stop()
    {
        if (_host is not { } host)
            return;
        _host = null;
        host.Services.GetRequiredService<AppUpdates>().Dispose();
        host.Services.GetRequiredService<ClaudeTracker>().Dispose();
        host.Services.GetRequiredService<SessionStore>().Dispose();
        host.Services.GetService<JumpListUpdates>()?.Dispose();
        host.Services.GetRequiredService<Portraits>().Dispose();
        host.Services.GetRequiredService<Clones>().Dispose();
        try
        {
            // Windows does not wait long when the user signs out.
            Task.Run(() => host.StopAsync(TimeSpan.FromSeconds(2))).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is OperationCanceledException or AggregateException)
        {
            // The program ends anyway. The settings are more important.
        }

        host.Services.GetRequiredService<SettingsStore>().Dispose();
        host.Dispose();
    }

    private sealed class CommonSetup(DataFolder folder, Action<Action> post) : IServiceSetupContainer
    {
        public void SetupServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddSingleton(folder);
            services.AddSingleton(post);
        }
    }
}
