using Fex.App.Tabs;
using Fex.Core.Git;
using Fex.Core.Navigation;
using Fex.Core.Settings;

namespace Fex.App.Git;

/// <summary>What the user has entered or chosen in a repository and expects to find again.</summary>
public sealed class RepositoryDraft
{
    public string Message { get; set; } = "";

    /// <summary>Paths that the user does not want to commit.</summary>
    public HashSet<string> Unticked { get; } = new(StringComparer.Ordinal);

    public string? SelectedCommit { get; set; }

    public double HistoryOffset { get; set; }

    /// <summary>The unfinished operation comes from a pull in this app.</summary>
    public bool IsFromPull { get; set; }
}

/// <summary>Follows the repository of the active tab for one window. Used on the UI thread.</summary>
public sealed class RepositoryModel(RepositoryService service, SettingsStore settings, Action<Action> post) : IDisposable
{
    private readonly Dictionary<string, RepositoryDraft> _drafts = new(StringComparer.OrdinalIgnoreCase);
    private IRepositorySession? _session;
    private string? _root;
    private Location? _location;
    private int _search;
    private bool _isVisible, _isCovered, _isMinimized, _areChangesNeeded;
    private TaskCompletionSource<RepositoryState?> _known = new();

    /// <summary>Null outside of repositories, without git, and until something is known.</summary>
    public RepositoryState? State { get; private set; }

    public RepositoryDraft Draft { get; private set; } = new();

    /// <summary>The folder lies in a repository. Git may still have to answer, or may not be installed.</summary>
    public bool IsFound => _root is not null;

    /// <summary>Whether the search is over. Then <see cref="State"/> is null if there is no repository to show.</summary>
    public bool IsKnown => State is not null || _location is not FolderLocation || _known.Task.IsCompleted;

    /// <summary>Follow the settings, so that all windows show the same view.</summary>
    public RepositoryView View => settings.Current.RepositoryView;

    public event Action? Changed;

    /// <summary>Finds the repository of the tab's folder, unless that is known already.</summary>
    public void Follow(TabViewModel? tab)
    {
        // A tab that has not opened its folder yet must not touch it.
        var location = tab is { HasOpened: true } ? tab.Location : null;
        if (Equals(location, _location))
            return;
        _location = location;
        Find();
    }

    private async void Find()
    {
        var search = ++_search;
        if (_location is not FolderLocation folder)
        {
            Leave();
            return;
        }

        // Nothing of a repository may be shown outside of it, not even while looking for the next one.
        if (_root is not null && !IsInside(folder.Path, _root))
            Leave();
        else if (_known.Task.IsCompleted && _root is null)
            _known = new();

        string? root = null;
        try
        {
            root = await service.FindRoot(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException or TimeoutException)
        {
            // The file list says why the folder cannot be read.
        }

        if (search != _search)
            return;
        if (root is null)
        {
            Leave();
            if (_known.TrySetResult(null))
                Changed?.Invoke();
        }
        else if (_root is null || !root.Equals(_root, StringComparison.OrdinalIgnoreCase))
        {
            Enter(root, folder);
        }
    }

    private static bool IsInside(string path, string root) =>
        (path.TrimEnd('\\') + "\\").StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    private void Enter(string root, FolderLocation folder)
    {
        if (_root is not null)
            Leave();
        _root = root;
        if (!_drafts.TryGetValue(root, out var draft))
            _drafts[root] = draft = new RepositoryDraft();
        Draft = draft;
        IRepositorySession? own = null;
        own = _session = service.Open(folder, state => post(() =>
        {
            if (own is null || own != _session)
                return;
            if (state?.Operation == GitOperation.None && State?.Operation != GitOperation.None)
                Draft.IsFromPull = false;
            State = state;
            _known.TrySetResult(state);
            UpdateParts();
            Changed?.Invoke();
        }));
        UpdateParts();
    }

    private void Leave()
    {
        if (_root is null)
            return;
        _session?.Dispose();
        (_session, _root) = (null, null);
        Draft = new RepositoryDraft();
        _known.TrySetResult(null);
        _known = new();
        if (State is null)
            return;
        State = null;
        Changed?.Invoke();
    }

    /// <summary>Whether the pane with the repository can be seen. Otherwise the history is not read.</summary>
    /// <param name="isCovered">Only the number of changes can be seen, because the pane shows something else.</param>
    public void SetVisible(bool isVisible, bool isCovered = false)
    {
        if ((_isVisible, _isCovered) == (isVisible, isCovered))
            return;
        (_isVisible, _isCovered) = (isVisible, isCovered);
        UpdateParts();
    }

    /// <summary>A dialog wants to know whether there are changes, even if nothing else shows them.</summary>
    public void SetChangesNeeded(bool areNeeded)
    {
        _areChangesNeeded = areNeeded;
        UpdateParts();
    }

    /// <summary>Nobody sees anything of a minimized window.</summary>
    public void SetMinimized(bool isMinimized)
    {
        if (_isMinimized == isMinimized)
            return;
        _isMinimized = isMinimized;
        UpdateParts();
    }

    /// <summary>Shows a view of the repository, also if the user otherwise prefers the solution.</summary>
    public void SetView(RepositoryView view) => settings.Update(s => s with { RepositoryView = view, PrefersSolution = false });

    /// <summary>Another window may have changed the view.</summary>
    public void OnSettingsChanged()
    {
        UpdateParts();
        if (State is not null)
            Changed?.Invoke();
    }

    private RepositoryParts _parts = (RepositoryParts)(-1);
    private IRepositorySession? _partsOf;

    private void UpdateParts()
    {
        // The number of changes is always visible with the pane, and the status bar can show it as well.
        var parts = _isVisible || _areChangesNeeded || settings.Current.StatusBar.NeedsChanges ? RepositoryParts.Changes : RepositoryParts.None;
        if (_isVisible && !_isCovered && View == RepositoryView.History)
            parts |= RepositoryParts.History;
        if (_isMinimized)
            parts = RepositoryParts.None;
        if (_session is null || (parts, _session) == (_parts, _partsOf))
            return;
        (_parts, _partsOf) = (parts, _session);
        _session.Show(parts);
    }

    /// <summary>Reads everything again, and looks whether the folder has become part of a repository.</summary>
    public void Refresh()
    {
        _session?.Refresh();
        Find();
    }

    /// <summary>The state as soon as it is known. Null if there is no repository.</summary>
    public Task<RepositoryState?> Known() => State is null ? _known.Task : Task.FromResult<RepositoryState?>(State);

    public void LoadMore() => _session?.LoadMore();

    public void Cancel() => _session?.Cancel();

    public Task<GitCommitDetails> ReadDetails(string commit, CancellationToken cancellation) =>
        _session?.ReadDetails(commit, cancellation) ?? Task.FromCanceled<GitCommitDetails>(new CancellationToken(true));

    /// <summary>A command goes on when the user moves elsewhere, so its repository is fixed here.</summary>
    public (IRepositorySession Session, string Root, RepositoryDraft Draft)? Current =>
        _session is { } session && _root is { } root && State is not null ? (session, root, Draft) : null;

    public void Dispose()
    {
        _search++;
        _session?.Dispose();
        _session = null;
        _known.TrySetResult(null);
    }
}
