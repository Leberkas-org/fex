using Avalonia.Controls;
using Avalonia.Threading;
using Fex.App.Programs;
using Fex.App.Tabs;
using Fex.App.Windows;
using Fex.Core.Claude;
using Fex.Core.Git;
using Fex.Core.Navigation;
using Fex.Core.StatusBar;

namespace Fex.App.Claude;

/// <summary>What windows need for the sessions of Claude Code.</summary>
public sealed record ClaudeFeature(ClaudeSessions Sessions, RepositoryService Repositories);

/// <summary>The sessions as one window shows them: which belong to its tabs, and the list. Used on the UI thread.</summary>
public sealed class WindowSessions
{
    private readonly ClaudeFeature _feature;
    private readonly ProgramsFeature _programs;
    private readonly TabOpener _opener;
    private readonly ExplorerWindow _window;
    private readonly Action<Action> _post;

    /// <summary>The repositories around the folders of tabs. Null for a folder outside of them, or while that is not known.</summary>
    private readonly Dictionary<TabViewModel, (FolderLocation Folder, string? Root)> _roots = [];

    private Flyout? _flyout;
    private bool _isClosed;

    public WindowSessions(ClaudeFeature feature, ProgramsFeature programs, TabOpener opener, ExplorerWindow window, Action<Action> post)
    {
        (_feature, _programs, _opener, _window, _post) = (feature, programs, opener, window, post);
        feature.Sessions.Changed += Update;
    }

    public bool IsAvailable => _feature.Sessions.IsAvailable;

    /// <summary>The open list.</summary>
    internal SessionList? List { get; private set; }

    /// <summary>The sessions, or what belongs to a tab.</summary>
    public event Action? Changed;

    /// <summary>The most urgent state of the running sessions that belong to a tab. Null if there are none.</summary>
    public ClaudeState? StateOf(TabViewModel tab) => SessionGroups.MostUrgent(_feature.Sessions.Sessions, FolderOf(tab)?.Path, RootOf(tab));

    /// <summary>The running sessions that belong to a tab. Null if there are none.</summary>
    public SessionCounts? CountsOf(TabViewModel tab)
    {
        var (folder, root) = (FolderOf(tab)?.Path, RootOf(tab));
        var sessions = _feature.Sessions.Sessions.Where(s => s.IsRunning && SessionGroups.BelongsTo(s, folder, root)).ToList();
        return sessions.Count == 0
            ? null
            : new(sessions.Count(s => s.State == ClaudeState.NeedsUser), sessions.Count(s => s.State == ClaudeState.Working), sessions.Count);
    }

    /// <summary>Starts a session that outlives its window, if Claude Code can do that.</summary>
    public async Task<string?> Start(Core.Programs.ConsolePrograms programs, string folder)
    {
        if (!await _feature.Sessions.WhenKnown())
            return await _programs.Terminal.StartClaudeCode(programs, folder);
        var error = await _programs.Terminal.StartClaudeSession(programs, folder);
        _post(_feature.Sessions.Refresh);
        return error;
    }

    private static FolderLocation? FolderOf(TabViewModel tab) => tab.Location as FolderLocation;

    private string? RootOf(TabViewModel tab)
    {
        // A tab that has not opened its folder yet must not touch it. Without sessions there is nothing to find out.
        if (!tab.HasOpened || FolderOf(tab) is not { } folder || !_feature.Sessions.Sessions.Any(s => s.IsRunning))
            return null;
        if (_roots.TryGetValue(tab, out var known) && known.Folder.Equals(folder))
            return known.Root;

        // Inside of the same repository, nothing may flicker meanwhile.
        var root = known.Root is { } before && Paths.IsSameOrInside(folder.Path, before) ? before : null;
        _roots[tab] = (folder, root);
        _ = Find(tab, folder);
        return root;
    }

    private async Task Find(TabViewModel tab, FolderLocation folder)
    {
        string? root;
        try
        {
            root = await _feature.Repositories.FindRoot(folder).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return;
        }

        _post(() =>
        {
            if (_isClosed || !_roots.TryGetValue(tab, out var known) || !known.Folder.Equals(folder) || known.Root == root)
                return;
            _roots[tab] = (folder, root);
            Update();
        });
    }

    /// <summary>Tabs were closed or moved to another window.</summary>
    public void ForgetTabs()
    {
        foreach (var gone in _roots.Keys.Where(t => _window.Tabs.IndexOf(t) < 0).ToList())
            _roots.Remove(gone);
    }

    private void Update()
    {
        if (!IsAvailable)
            _flyout?.Hide();
        ShowIn(List);
        Changed?.Invoke();
    }

    private void ShowIn(SessionList? list)
    {
        if (list is null || _window.Tabs.Active is not { } tab)
            return;
        list.Show(SessionGroups.Of(_feature.Sessions.Sessions, FolderOf(tab)?.Path, RootOf(tab)), tab.Location.DisplayName);
    }

    /// <param name="at">What was clicked.</param>
    public void ShowList(Control at, PlacementMode placement)
    {
        if (!IsAvailable)
            return;
        var list = new SessionList { MaxHeight = Math.Max(160, Math.Min(460, _window.Bounds.Height - 150)) };
        ShowIn(list);
        var flyout = new Flyout { Placement = placement, Content = list };
        list.OpenRequested += session =>
        {
            flyout.Hide();
            _ = Open(session);
        };
        list.FolderRequested += session =>
        {
            flyout.Hide();
            GoTo(session);
        };
        list.StopRequested += session => _ = Stop(session);

        // The flyout itself first takes the first control, which is the link to a folder.
        flyout.Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (List == list)
                list.FocusFirst();
        }, DispatcherPriority.Input);
        flyout.Closed += (_, _) =>
        {
            if (List == list)
                (List, _flyout) = (null, null);
        };
        (List, _flyout) = (list, flyout);
        flyout.ShowAt(at);
    }

    private async Task Open(ClaudeSession session)
    {
        if (_window.Tabs.Active is not { } tab || session.Id is not { } id || _programs.Search.Console is not { ClaudeCode: not null } programs)
            return;
        if (await _programs.Terminal.OpenClaudeSession(programs, session.Folder, id) is { } error)
            tab.ShowError($"'{session.Name}' could not be opened. {error}");
        _post(_feature.Sessions.Refresh);
    }

    private async Task Stop(ClaudeSession session)
    {
        var tab = _window.Tabs.Active;
        if (await _feature.Sessions.Stop(session) is { } error)
            tab?.ShowError($"'{session.Name}' could not be stopped. {error}");
    }

    private void GoTo(ClaudeSession session)
    {
        if (!LocationParser.TryParse(session.Folder, out var location, out var error))
        {
            _window.Tabs.Active?.ShowError(error);
            return;
        }

        if (_window.Tabs.All.FirstOrDefault(t => t.Location.Equals(location)) is { } tab)
            _window.Tabs.Activate(tab);
        else
            _window.Tabs.Add(_opener.Open(location));
    }

    public void Close()
    {
        _isClosed = true;
        _feature.Sessions.Changed -= Update;
        _flyout?.Hide();
    }
}
