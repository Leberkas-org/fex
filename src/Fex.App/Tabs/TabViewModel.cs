using Fex.App.Files;
using Fex.Core.Folders;
using Fex.Core.Locations;
using Fex.Core.Settings;
using Fex.Core.Tabs;

namespace Fex.App.Tabs;

/// <summary>How the shown items have changed, which decides what happens to the scroll position.</summary>
public enum ItemsChange
{
    /// <summary>Another location: scroll to where the user last was.</summary>
    Navigated,

    /// <summary>Items were added, removed or renamed: keep the visible ones in place.</summary>
    Updated,

    /// <summary>The user changed the order, filter or view: keep the focused item visible.</summary>
    Rearranged,
}

/// <summary>
/// Everything a tab shows and remembers. Belongs to the UI thread and not to any window, so a tab can move between
/// windows with all of its state and running work.
/// </summary>
public sealed class TabViewModel : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly ITabService _tabs;
    private readonly Action<Action> _post;
    private readonly bool _isRestored;
    private ITabSession? _session;
    private string? _unreachable;
    private bool _disposed;
    private bool _rearranged;
    private bool _navigated;

    /// <param name="post">Runs an action on the UI thread, in order.</param>
    /// <param name="isRestored">
    /// Do nothing until <see cref="Start"/>, and stay at the location even if it cannot be opened.
    /// </param>
    public TabViewModel(ITabService tabs, SettingsStore settings, Location location, Action<Action> post, bool isRestored = false)
    {
        _tabs = tabs;
        _post = post;
        _isRestored = isRestored;
        _settings = settings;
        Location = location;
        View = settings.ViewOf(location);
        HasOpened = !isRestored;
        settings.Changed += OnSettingsChanged;
        Selection.Changed += OnSelectionChanged;
        if (!isRestored)
            Start();
    }

    public Location Location { get; private set; }

    /// <summary>Target of a navigation that has not succeeded yet.</summary>
    public Location? Pending { get; private set; }

    public bool IsLoading { get; private set; }

    /// <summary>False for a restored tab that has not shown its folder yet. Nothing should touch the folder then.</summary>
    public bool HasOpened { get; private set; }

    /// <summary>Why a restored tab does not show its folder. The user can refresh to try again.</summary>
    public string? Unreachable => HasOpened || IsLoading ? null : _unreachable;

    public bool CanGoBack { get; private set; }

    public bool CanGoForward { get; private set; }

    public bool CanGoUp => Location.Parent is not null;

    public FolderView View { get; private set; }

    public string Filter { get; private set; } = "";

    public SelectionModel Selection { get; } = new();

    public IReadOnlyList<FolderItem> Items => Selection.Items;

    /// <summary>Explains why the last navigation failed, until the next one.</summary>
    public string? Error { get; private set; }

    /// <summary>Written by the file list. Along the scrolling direction of the current view.</summary>
    public double ScrollOffset { get; set; }

    /// <summary>Location, history, loading state or error.</summary>
    public event Action? StateChanged;

    public event Action<ItemsChange>? ItemsChanged;

    public event Action? SelectionChanged;

    public event Action? ViewChanged;

    /// <summary>Opens the folder unless that has been done already.</summary>
    public void Start()
    {
        if (_session is not null || _disposed)
            return;
        IsLoading = true;
        View = _settings.ViewOf(Location);
        _session = _tabs.Open(Location, _settings.Current.ShowHiddenItems, e => _post(() => On(e)), _isRestored);
    }

    public void Navigate(Location location) => Send(new TabCommand.Navigate(location, Remember()));

    public void GoBack() => Send(new TabCommand.GoBack(Remember()));

    public void GoForward() => Send(new TabCommand.GoForward(Remember()));

    public void GoUp() => Send(new TabCommand.GoUp(Remember()));

    public void Refresh() => Send(new TabCommand.Refresh());

    public void Cancel() => Send(new TabCommand.Cancel());

    public void ShowError(string? message)
    {
        Error = message;
        StateChanged?.Invoke();
    }

    public void SetFilter(string filter)
    {
        if (filter == Filter)
            return;
        Filter = filter;
        Rearrange();
    }

    /// <summary>Sorts by a column, or reverses the order if it already is the sorting column.</summary>
    public void SortBy(SortColumn column) =>
        SetView(View with { SortColumn = column, Descending = View.SortColumn == column && !View.Descending });

    public void SetView(FolderView view)
    {
        if (view == View)
            return;
        var sortChanged = view.Sort != View.Sort;
        View = view;
        _settings.Remember(Location, view);
        ViewChanged?.Invoke();
        if (sortChanged)
            Rearrange();
    }

    public void SetMode(FolderViewMode mode) => SetView(View with { Mode = mode });

    public void Dispose()
    {
        _disposed = true;
        _settings.Changed -= OnSettingsChanged;
        _session?.Dispose();
    }

    private TabViewState Remember() => new(Selection.SelectedNames, Selection.Focused, ScrollOffset);

    private void Send(TabCommand command)
    {
        Start();
        _session?.Send(command);
    }

    private void OnSettingsChanged()
    {
        // A tab that has not started yet reads the settings when it does.
        if (_session is not null)
            Rearrange();
    }

    private void OnSelectionChanged() => SelectionChanged?.Invoke();

    private void Rearrange()
    {
        _rearranged = true;
        Send(new TabCommand.Arrange(new Arrangement(View.Sort, Filter, _settings.Current.ShowHiddenItems)));
    }

    private void On(TabEvent e)
    {
        if (_disposed)
            return;
        switch (e)
        {
            case TabEvent.Loading loading:
                IsLoading = true;

                // Also repeated for a navigation that is already known, which must not remove what was reported since.
                if (loading.Pending is not null && !loading.Pending.Equals(Pending))
                    Error = null;
                Pending = loading.Pending;
                StateChanged?.Invoke();
                break;

            case TabEvent.Idle:
                IsLoading = false;
                Pending = null;
                StateChanged?.Invoke();
                break;

            case TabEvent.Navigated navigated:
                Location = navigated.Location;
                HasOpened = true;
                CanGoBack = navigated.CanGoBack;
                CanGoForward = navigated.CanGoForward;
                Pending = null;
                Filter = "";
                View = _settings.ViewOf(Location);
                ScrollOffset = navigated.Restore.ScrollOffset;
                _navigated = true;
                Selection.Reset(navigated.Restore.Selected, navigated.Restore.Focused);
                ViewChanged?.Invoke();
                StateChanged?.Invoke();
                break;

            case TabEvent.Items items:
                Selection.SetItems(items.Shown, items.Renamed, items.IsComplete);
                var change = _navigated ? ItemsChange.Navigated : _rearranged ? ItemsChange.Rearranged : ItemsChange.Updated;
                _rearranged = false;

                // The place to scroll back to may only exist once the whole folder has been read.
                if (items.IsComplete)
                    _navigated = false;
                ItemsChanged?.Invoke(change);
                break;

            case TabEvent.Failed failed:
                if (!HasOpened && failed.Location.Equals(Location))
                    _unreachable = failed.Message;
                else
                    Error = failed.Message;
                StateChanged?.Invoke();
                break;
        }
    }
}
