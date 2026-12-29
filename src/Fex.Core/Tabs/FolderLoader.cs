using Akka.Actor;
using Fex.Core.Folders;
using Fex.Core.Locations;

namespace Fex.Core.Tabs;

/// <summary>Reads one location once and reports batches to its parent. Stopping it abandons the read.</summary>
internal sealed class FolderLoader : ReceiveActor
{
    public sealed record Batch(int Generation, IReadOnlyList<FolderItem> Items);

    public sealed record Finished(int Generation, FolderUnavailableException? Error);

    private readonly CancellationTokenSource _cancellation = new();
    private readonly int _generation;
    private readonly Location _location;
    private readonly TabServices _services;

    public FolderLoader(int generation, Location location, TabServices services)
    {
        _generation = generation;
        _location = location;
        _services = services;
    }

    protected override void PreStart()
    {
        // The parent may only be read here, not on the reading thread.
        var parent = Context.Parent;
        var token = _cancellation.Token;
        _services.Threads.Run(_location, () =>
        {
            foreach (var items in _services.Reader.Read(_location, token))
                parent.Tell(new Batch(_generation, items));
            return true;
        }, token).ContinueWith(task =>
        {
            if (task.IsCanceled)
                return;
            var error = task.Exception?.InnerException;
            parent.Tell(new Finished(_generation, error switch
            {
                null => null,
                FolderUnavailableException unavailable => unavailable,
                _ => new FolderUnavailableException(
                    UnavailableReason.Unreachable, $"'{_location}' could not be read. {error.Message}", error),
            }));
        }, TaskScheduler.Default);
    }

    protected override void PostStop() => _cancellation.Cancel();
}
