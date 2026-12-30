using Akka.Actor;
using Akka.Event;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Fex.App.Git;
using Fex.App.Startup;
using Fex.App.Updates;
using Fex.App.Windows;
using Fex.Core.Files;
using Fex.Core.Git;
using Fex.Core.Navigation;
using Fex.Core.Sessions;
using Fex.Core.Settings;
using Fex.Core.Tests;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Servus.Application.Startup;

namespace Fex.App.Tests.Startup;

public sealed class AppHostTests : IDisposable
{
    private readonly TestShell _shell = new();
    private readonly TempFolder _temp = new();

    public void Dispose()
    {
        _shell.Dispose();
        _temp.Dispose();
    }

    [AvaloniaFact]
    public void Every_registered_service_can_be_created()
    {
        var types = _shell.Registered.Select(s => s.ServiceType)
            .Where(t => !t.ContainsGenericParameters && t.FullName!.Contains("Fex.", StringComparison.Ordinal)).Distinct().ToList();

        Assert.True(types.Count > 30);
        foreach (var type in types)
        {
            var service = _shell.Services.Provider.GetRequiredService(type);
            (service as ExplorerWindow)?.Close();
        }
    }

    [AvaloniaFact]
    public void Installed_copy_uses_the_real_services()
    {
        // Only creates them. Nothing here is started or changed.
        var host = Start(isInstalled: true);
        var services = host.WaitForStart();
        Assert.IsType<Fex.Windows.Settings.ExplorerKey>(services.GetRequiredService<IExplorerKey>());
        Assert.IsType<Fex.Windows.Files.FileOperationRunner>(services.GetRequiredService<IFileOperationRunner>());
        host.Stop();
    }

    [AvaloniaFact]
    public void Actors_only_report_warnings()
    {
        var system = _shell.Services.Provider.GetRequiredService<ActorSystem>();
        Assert.Equal("fex", system.Name);
        Assert.Equal("WARNING", system.Settings.LogLevel);
        Assert.Equal(LogLevel.WarningLevel, system.EventStream.LogLevel);
    }

    [AvaloniaFact]
    public async Task Nothing_of_the_user_interface_is_created_before_the_app_asks()
    {
        var threads = new List<int>();
        var host = Start(new Extra(services =>
        {
            services.AddSingleton<Action<Action>>(_ =>
            {
                threads.Add(Environment.CurrentManagedThreadId);
                return a => Dispatcher.UIThread.Post(a);
            });
        }));

        // Everything that belongs to the UI thread needs a way back to it.
        await Task.Delay(300);
        Assert.Empty(threads);
        host.WaitForStart();
        Assert.Equal([Environment.CurrentManagedThreadId], threads);
        host.Stop();
    }

    [AvaloniaFact]
    public void Failure_reaches_the_app()
    {
        var host = Start(new Extra(_ => throw new InvalidOperationException("broken")));
        Assert.Equal("broken", Assert.Throws<InvalidOperationException>(() => host.WaitForStart()).Message);

        // There is nothing to end, but it must not fail either.
        host.Stop();
    }

    [AvaloniaFact]
    public async Task Everything_ends_in_order()
    {
        using var server = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        server.Start();
        var order = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var (updater, avatars) = (new Endless("updates", order), new Endless("portraits", order));
        var clock = new ManualClock();
        var host = Start(new Extra(services =>
        {
            services.AddSingleton<IUpdater>(updater);
            services.AddSingleton<Func<IAvatars>>(() => avatars);
            services.AddSingleton<TimeProvider>(clock);
            services.AddSingleton(p => new SessionStore(
                _temp.Path, () =>
                {
                    order.Enqueue("session");
                    return [];
                }, p.GetRequiredService<Action<Action>>()));
        }));
        var services = host.WaitForStart();
        var settings = services.GetRequiredService<SettingsStore>();
        services.GetRequiredService<ActorSystem>().RegisterOnTermination(() =>
        {
            order.Enqueue("actors");
            settings.Update(s => s with { WindowWidth = 1234 });
        });

        // Something is under way everywhere.
        settings.Update(s => s with { ProfilePictures = true });
        using (var picture = new RenderTargetBitmap(new PixelSize(20, 20)))
        using (var context = picture.CreateDrawingContext())
            services.GetRequiredService<Portraits>().Draw(context, "A", "a@example.com", new Point(10, 10), 8, Brushes.White);
        services.GetRequiredService<AppUpdates>().Start();
        clock.Advance(AppUpdates.FirstSearch);
        var clones = services.GetRequiredService<Clones>();
        Assert.True(GitAddress.TryParse($"http://localhost:{((System.Net.IPEndPoint)server.LocalEndpoint).Port}/a.git", out var address));
        var clone = clones.Run(address, (FolderLocation)LocationParser.FromPath(_temp.Folder("clones").Path));
        clones.Running.Single().Cancellation.Token.Register(() => order.Enqueue("clones"));
        await Task.WhenAll(updater.Started, avatars.Started).WaitAsync(TimeSpan.FromSeconds(10));
        services.GetRequiredService<SessionStore>().SaveSoon();

        host.Stop();

        Assert.Equal(["updates", "session", "portraits", "clones", "actors"], order);
        using var again = new SettingsStore(_temp.Path, () => []);
        Assert.Equal(1234, again.Current.WindowWidth);

        // A second end does nothing.
        host.Stop();
        await clone.WaitAsync(TimeSpan.FromSeconds(10));
    }

    /// <summary>Works until it is told to end.</summary>
    private sealed class Endless(string name, System.Collections.Concurrent.ConcurrentQueue<string> order) : IUpdater, IAvatars
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Started => _started.Task;

        public string? FindDownloaded() => null;

        public async Task<string?> Download(CancellationToken cancellation)
        {
            await Work(cancellation);
            return null;
        }

        public void InstallAfterExit(bool restart)
        {
        }

        public async Task<byte[]?> Get(string email, CancellationToken cancellation)
        {
            await Work(cancellation);
            return null;
        }

        public void Clear()
        {
        }

        private Task Work(CancellationToken cancellation)
        {
            cancellation.Register(() => order.Enqueue(name));
            _started.TrySetResult();
            return Task.Delay(Timeout.InfiniteTimeSpan, cancellation);
        }
    }

    private AppHost Start(params IEnumerable<ISetupContainer> more) => Start(false, more);

    private AppHost Start(bool isInstalled, params IEnumerable<ISetupContainer> more) =>
        AppHost.Start(new DataFolder(_temp.Path), isInstalled, updater: null, jumpList: null, a => Dispatcher.UIThread.Post(a), more);

    private sealed class Extra(Action<IServiceCollection> add) : IServiceSetupContainer
    {
        public void SetupServices(IServiceCollection services, IConfiguration configuration) => add(services);
    }
}
