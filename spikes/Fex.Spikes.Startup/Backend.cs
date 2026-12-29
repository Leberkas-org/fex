#if SPIKE_AKKA
using Akka.Actor;
#endif

namespace Fex.Spikes.Startup;

/// <summary>Loads a folder in the background, through an actor or a plain task depending on the build.</summary>
internal static class Backend
{
#if SPIKE_AKKA
    public const string Kind = "akka";

    public static async Task<Func<Task>> LoadAsync(string folder, Report report, Action<IReadOnlyList<Entry>> onBatch, Action onDone)
    {
        var started = report.Now;
        var system = ActorSystem.Create("fex", "akka.stdout-loglevel = WARNING\nakka.loglevel = WARNING");
        var loader = system.ActorOf(Props.Create(() => new LoaderActor()), "loader");
        var pong = await loader.Ask<Pong>(new Ping(), TimeSpan.FromSeconds(5));
        report.Set("backendReadyMs", report.Now - started);
        report.Set("actorReplied", pong is not null);
        loader.Tell(new Load(folder, onBatch, onDone));
        return () => system.Terminate();
    }

    private sealed record Ping;
    private sealed record Pong;
    private sealed record Load(string Folder, Action<IReadOnlyList<Entry>> OnBatch, Action OnDone);

    private sealed class LoaderActor : ReceiveActor
    {
        public LoaderActor()
        {
            Receive<Ping>(_ => Sender.Tell(new Pong()));
            Receive<Load>(load =>
            {
                FolderReader.Read(load.Folder, load.OnBatch);
                load.OnDone();
            });
        }
    }
#else
    public const string Kind = "task";

    public static Task<Func<Task>> LoadAsync(string folder, Report report, Action<IReadOnlyList<Entry>> onBatch, Action onDone)
    {
        report.Set("backendReadyMs", 0d);
        _ = Task.Run(() =>
        {
            FolderReader.Read(folder, onBatch);
            onDone();
        });
        return Task.FromResult<Func<Task>>(() => Task.CompletedTask);
    }
#endif
}
