using Akka.Actor;
using Fex.Core.Folders;
using Fex.Core.Locations;

namespace Fex.Core.Tabs;

/// <summary>What tab actors need from the rest of the app.</summary>
/// <param name="SortFor">Remembered sorting of a location. Called from actor threads.</param>
public sealed record TabServices(
    IFolderReader Reader,
    ItemArranger Arranger,
    DeviceThreads Threads,
    IDriveSource Drives,
    IPinnedFolders Pinned,
    Func<Location, FolderSort> SortFor);

/// <summary>A running tab. Disposing it stops all of its work.</summary>
public interface ITabSession : IDisposable
{
    void Send(TabCommand command);
}

public interface ITabService
{
    /// <param name="publish">Called on an actor thread, one event at a time.</param>
    /// <param name="keepLocation">Stay at a location that cannot be opened, instead of showing This PC.</param>
    ITabSession Open(Location location, bool showHidden, Action<TabEvent> publish, bool keepLocation = false);
}

public sealed class TabService(ActorSystem system, TabServices services) : ITabService
{
    public ITabSession Open(Location location, bool showHidden, Action<TabEvent> publish, bool keepLocation = false)
    {
        var actor = system.ActorOf(Props.Create(() => new TabActor(location, showHidden, services, publish, keepLocation)));
        return new Session(system, actor);
    }

    private sealed class Session(ActorSystem system, IActorRef actor) : ITabSession
    {
        public void Send(TabCommand command) => actor.Tell(command);

        public void Dispose() => system.Stop(actor);
    }
}
