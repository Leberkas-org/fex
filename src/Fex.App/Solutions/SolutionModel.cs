using Fex.App.Tabs;
using Fex.Core.Files;
using Fex.Core.Navigation;
using Fex.Core.Solutions;

namespace Fex.App.Solutions;

/// <summary>How the user has left the tree of a solution.</summary>
public sealed class SolutionDraft
{
    /// <summary>Rows that start unfolded and were folded, by key.</summary>
    public HashSet<string> Folded { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Rows that start folded and were unfolded, by key.</summary>
    public HashSet<string> Unfolded { get; } = new(StringComparer.OrdinalIgnoreCase);

    public double Offset { get; set; }
}

/// <param name="Path">The .slnx file.</param>
/// <param name="Solution">Null until it is read.</param>
/// <param name="Choices">All solutions of the open folder, the nearest first.</param>
public sealed record SolutionState(string Path, Solution? Solution, IReadOnlyList<string> Choices);

/// <summary>Follows the solution of the active tab for one window. Used on the UI thread.</summary>
public sealed class SolutionModel(DeviceThreads threads, Action<Action> post) : IDisposable
{
    private readonly Dictionary<string, SolutionDraft> _drafts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What the user has chosen instead of the nearest solution.</summary>
    private readonly Dictionary<string, string> _chosen = new(StringComparer.OrdinalIgnoreCase);

    private Location? _location;
    private CancellationTokenSource? _search;
    private SolutionWatcher? _watcher;
    private string? _watched;
    private bool _isVisible, _isDisposed;

    /// <summary>The location has changed since the last search, or files have.</summary>
    private bool _isLocationNew, _isStale;

    /// <summary>Null if the folder has none, and until one is found.</summary>
    public SolutionState? State { get; private set; }

    /// <summary>Whether the search is over. Then <see cref="State"/> is null if there is no solution.</summary>
    public bool IsKnown { get; private set; } = true;

    /// <summary>The project that the open folder belongs to.</summary>
    public SolutionProject? Current => _location is FolderLocation folder ? State?.Solution?.ProjectOf(folder.Path) : null;

    public SolutionDraft Draft => State is null ? new() : DraftOf(State.Path);

    public event Action? Changed;

    private SolutionDraft DraftOf(string path) => _drafts.TryGetValue(path, out var draft) ? draft : _drafts[path] = new();

    public void Follow(TabViewModel? tab)
    {
        // A tab that has not opened its folder yet must not touch it.
        var location = tab is { HasOpened: true } ? tab.Location : null;
        if (Equals(location, _location))
            return;
        _location = location;
        _isLocationNew = true;

        // Nothing of a solution may be shown elsewhere, not even while looking for the next one.
        var folder = (location as FolderLocation)?.Path;
        if (State is not null && (folder is null || !Contains(State.Path, folder) && Current is null))
            State = null;
        IsKnown = folder is null || State is not null;
        Changed?.Invoke();
        Search();
    }

    private static bool Contains(string solution, string folder) =>
        (folder.TrimEnd('\\') + "\\").StartsWith(Path.GetDirectoryName(solution)!.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    /// <summary>Nothing is searched or read while the pane cannot be seen.</summary>
    public void SetVisible(bool isVisible)
    {
        if (_isVisible == isVisible)
            return;
        _isVisible = isVisible;
        Search();
    }

    /// <summary>Reads everything again.</summary>
    public void Refresh()
    {
        _isLocationNew = _isStale = true;
        Search();
    }

    /// <summary>Shows another one of the solutions that were found.</summary>
    public void Choose(string path)
    {
        if (State is not { } state || state.Path == path)
            return;
        lock (_chosen)
            _chosen[state.Choices[0]] = path;
        State = state with { Path = path, Solution = null };
        _isLocationNew = true;
        Changed?.Invoke();
        Search();
    }

    private async void Search()
    {
        if (!_isVisible || _isDisposed || !_isLocationNew && !_isStale)
            return;

        // Changes of files wait for the end, because a file that changes all the time would otherwise keep the view from ever updating.
        if (_search is not null && !_isLocationNew)
            return;
        _search?.Cancel();
        _search = null;
        var isStale = _isStale;
        _isLocationNew = _isStale = false;
        if (_location is not FolderLocation folder)
        {
            Unwatch();
            return;
        }

        var search = _search = new CancellationTokenSource();
        try
        {
            var state = State;
            var stays = state is not null && (state.Solution is null || Current is not null);
            var (path, choices) = await threads.Run(folder, () => Pick(folder.Path, state?.Path, stays, search.Token), search.Token);
            if (_search != search)
                return;
            IsKnown = true;
            if (path is null)
            {
                Unwatch();
                (_search, State) = (null, null);
                Changed?.Invoke();
                return;
            }

            var known = State?.Path == path ? State.Solution : null;
            var needsRead = isStale || known is null || _watched != path;
            if (State?.Path != path || !State.Choices.SequenceEqual(choices))
            {
                State = new SolutionState(path, known, choices);
                Changed?.Invoke();
            }

            if (needsRead)
                await Read(folder, path, search);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException or TimeoutException)
        {
            // The file list says why the folder cannot be read.
            if (_search != search)
                return;
            IsKnown = true;
            Changed?.Invoke();
        }

        if (_search != search)
            return;
        _search = null;
        Search();
    }

    private async Task Read(FolderLocation folder, string path, CancellationTokenSource search)
    {
        var watcher = _watched == path ? _watcher : null;
        if (watcher is null)
            Unwatch();
        SolutionWatcher? created = null;
        var solution = await threads.Run(folder, () =>
        {
            // One that comes too late must not stay.
            watcher ??= created = new SolutionWatcher(path, () => post(() =>
            {
                if (_watched != path)
                    return;
                _isStale = true;
                Search();
            }));
            try
            {
                var read = SolutionReader.Read(path, search.Token);
                watcher.Watch(read);
                return read;
            }
            catch
            {
                created?.Dispose();
                throw;
            }
        }, search.Token);
        if (_search != search)
        {
            created?.Dispose();
            return;
        }

        if (created is not null)
            (_watcher, _watched) = (created, path);
        State = State! with { Solution = solution };
        Changed?.Invoke();
    }

    /// <param name="stays">The open folder still belongs to the shown solution, even if there is a nearer one.</param>
    private (string? Path, IReadOnlyList<string> Choices) Pick(string folder, string? shown, bool stays, CancellationToken cancellation)
    {
        var found = SolutionFinder.Find(folder, cancellation);
        if (shown is not null && stays && File.Exists(shown))
            return (shown, found.Contains(shown, StringComparer.OrdinalIgnoreCase) ? found : [.. found, shown]);
        if (found.Count == 0)
            return (null, []);
        string? chosen;
        lock (_chosen)
            chosen = _chosen.GetValueOrDefault(found[0]);
        return (chosen is not null && found.Contains(chosen, StringComparer.OrdinalIgnoreCase) ? chosen : found[0], found);
    }

    private void Unwatch()
    {
        _watcher?.Dispose();
        (_watcher, _watched) = (null, null);
    }

    public void Dispose()
    {
        _isDisposed = true;
        _search?.Cancel();
        _search = null;
        Unwatch();
    }
}
