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
    private readonly ITabSession _session;
    private bool _disposed;
    private bool _rearranged;
    private bool _navigated;

    /// <param name="post">Runs an action on the UI thread, in order.</param>
    public TabViewModel(ITabService tabs, SettingsStore settings, Location location, Action<Action> post)
    {
        _settings = settings;
        Location = location;
        View = settings.ViewOf(location);
        _session = tabs.Open(location, settings.Current.ShowHiddenItems, e => post(() => On(e)));
        settings.Changed += OnSettingsChanged;
        Selection.Changed += OnSelectionChanged;
    }

    public Location Location { get; private set; }

    /// <summary>Target of a navigation that has not succeeded yet.</summary>
    public Location? Pending { get; private set; }

    public bool IsLoading { get; private set; } = true;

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

    public void Navigate(Location location) => _session.Send(new TabCommand.Navigate(location, Remember()));

    public void GoBack() => _session.Send(new TabCommand.GoBack(Remember()));

    public void GoForward() => _session.Send(new TabCommand.GoForward(Remember()));

    public void GoUp() => _session.Send(new TabCommand.GoUp(Remember()));

    public void Refresh() => _session.Send(new TabCommand.Refresh());

    public void Cancel() => _session.Send(new TabCommand.Cancel());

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
        _session.Dispose();
    }

    private TabViewState Remember() => new(Selection.SelectedNames, Selection.Focused, ScrollOffset);

    private void OnSettingsChanged() => Rearrange();

    private void OnSelectionChanged() => SelectionChanged?.Invoke();

    private void Rearrange()
    {
        _rearranged = true;
        _session.Send(new TabCommand.Arrange(new Arrangement(View.Sort, Filter, _settings.Current.ShowHiddenItems)));
    }

    private void On(TabEvent e)
    {
        if (_disposed)
            return;
        switch (e)
        {
            case TabEvent.Loading loading:
                IsLoading = true;
                Pending = loading.Pending;
                if (loading.Pending is not null)
                    Error = null;
                StateChanged?.Invoke();
                break;

            case TabEvent.Idle:
                IsLoading = false;
                Pending = null;
                StateChanged?.Invoke();
                break;

            case TabEvent.Navigated navigated:
                Location = navigated.Location;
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
                Error = failed.Message;
                StateChanged?.Invoke();
                break;
        }
    }
}
