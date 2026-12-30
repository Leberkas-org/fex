using Fex.App.Updates;
using Fex.Core.Git;
using Fex.Core.Navigation;

namespace Fex.App.Git;

/// <summary>A repository that is being copied from a server.</summary>
public sealed class Clone(GitAddress address)
{
    internal readonly CancellationTokenSource Cancellation = new();

    public GitAddress Address => address;

    /// <summary>Git's latest words.</summary>
    public string Progress { get; internal set; } = "";

    public void Cancel() => Cancellation.Cancel();
}

/// <summary>All running clones of the app. They do not depend on a tab or window. Used on the UI thread.</summary>
public sealed class Clones(RepositoryService repositories, RunningWork work, Action<Action> post) : IDisposable
{
    private readonly List<Clone> _running = [];
    private readonly HashSet<Task> _tasks = [];

    public IReadOnlyList<Clone> Running => _running;

    public event Action? Changed;

    public async Task<GitResult> Run(GitAddress address, FolderLocation parent)
    {
        var clone = new Clone(address);
        _running.Add(clone);
        Changed?.Invoke();
        var task = repositories.Clone(address, parent, text => post(() =>
        {
            clone.Progress = text;
            Changed?.Invoke();
        }), clone.Cancellation.Token);

        // Not the tracked one: it ends on the UI thread, which waits for this at the end of the app.
        _tasks.Add(task);
        try
        {
            return await work.Track(() => task);
        }
        finally
        {
            _tasks.Remove(task);
            _running.Remove(clone);
            Changed?.Invoke();
        }
    }

    /// <summary>Ends what is running, and leaves time for deleting the unfinished folders.</summary>
    public void Dispose()
    {
        foreach (var clone in _running)
            clone.Cancel();
        try
        {
            Task.WaitAll([.. _tasks], TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // Nobody is left to tell.
        }
    }
}
