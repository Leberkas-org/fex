using System.Collections.Immutable;
using Akka.Actor;
using Akka.Event;
using Fex.Core.Folders;
using Fex.Core.Locations;

namespace Fex.Core.Tabs;

/// <summary>
/// Owns what one tab shows: its location, history and items. A new location replaces the current one only once
/// its first items have arrived, so a failed or cancelled navigation leaves the tab as it was.
/// </summary>
internal sealed class TabActor : ReceiveActor
{
    private enum Step
    {
        Open,
        Back,
        Forward,

        /// <summary>Leaves a location that no longer exists, so it does not enter the history.</summary>
        Replace,
    }

    private sealed record Entry(Location Location, TabViewState View);

    private sealed record Navigation(
        int Generation, Location Target, Step Step, TabViewState Leaving, TabViewState Restore, IActorRef Watcher)
    {
        public IActorRef? Loader { get; set; }
    }

    private sealed record Arranged(int Id, FolderItem[] Items, bool IsComplete, ImmutableDictionary<string, string> Renamed);

    private sealed record ArrangeFailed(int Id, Exception Error);

    private sealed record FoundParent(int Generation, Location Parent);

    private static readonly ImmutableDictionary<string, string> NoRenames =
        ImmutableDictionary.Create<string, string>(StringComparer.Ordinal);

    private readonly ILoggingAdapter _log = Context.GetLogger();
    private readonly TabServices _services;
    private readonly Action<TabEvent> _publish;
    private readonly Stack<Entry> _back = new();
    private readonly Stack<Entry> _forward = new();
    private readonly List<FolderWatcher.Changed> _changesWhileReading = [];
    private int _generation;
    private Navigation? _pending;

    /// <summary>Where the tab stays while nothing could be opened yet. Null if it shows This PC in that case.</summary>
    private readonly Location? _kept;

    // The location being shown. The loader's generation differs from the watcher's after a re-read.
    private Location? _current;
    private int _watchGeneration;
    private int _loadGeneration;
    private IActorRef? _watcher;
    private IActorRef? _loader;
    private Dictionary<string, FolderItem> _items = NewItems();
    private Dictionary<string, FolderItem>? _reread;
    private bool _rereadAgain;
    private bool _isComplete;

    private Arrangement _arrangement;
    private int _arrangeId;
    private bool _arranging;
    private bool _arrangeAgain;
    private ImmutableDictionary<string, string> _renamed = NoRenames;

    public TabActor(Location start, bool showHidden, TabServices services, Action<TabEvent> publish, bool keepLocation)
    {
        _services = services;
        _publish = publish;
        _kept = keepLocation ? start : null;
        _arrangement = Arrangement.Default with { ShowHidden = showHidden };

        Receive<TabCommand.Navigate>(m => Navigate(m.Target, m.Leaving, TabViewState.Empty));
        Receive<TabCommand.GoBack>(m => Travel(_back, Step.Back, m.Leaving));
        Receive<TabCommand.GoForward>(m => Travel(_forward, Step.Forward, m.Leaving));
        Receive<TabCommand.GoUp>(m =>
        {
            if ((_current ?? _kept) is { Parent: { } parent } left)
                Navigate(parent, m.Leaving, TabViewState.Select(left.DisplayName));
        });
        Receive<TabCommand.Refresh>(_ => Reread());
        Receive<TabCommand.Cancel>(_ => Cancel());
        Receive<TabCommand.Arrange>(m =>
        {
            _arrangement = m.Arrangement;
            StartArranging();
        });

        Receive<FolderWatcher.Ready>(OnWatcherReady);
        Receive<FolderLoader.Batch>(OnBatch);
        Receive<FolderLoader.Finished>(OnFinished);
        Receive<FolderWatcher.Changed>(OnChanged);
        Receive<FolderWatcher.Reread>(m =>
        {
            if (m.Generation == _watchGeneration)
                Reread();
        });
        Receive<FolderWatcher.Gone>(m =>
        {
            if (m.Generation == _watchGeneration)
                LeaveMissingFolder();
        });
        Receive<FoundParent>(m =>
        {
            if (m.Generation == _watchGeneration && _pending is null)
                Start(m.Parent, Step.Replace, TabViewState.Empty, TabViewState.Empty);
        });

        Receive<Arranged>(OnArranged);
        Receive<ArrangeFailed>(m =>
        {
            _log.Error(m.Error, "Sorting failed");
            if (m.Id == _arrangeId)
                _arranging = false;
        });

        Start(start, Step.Open, TabViewState.Empty, TabViewState.Empty);
    }

    private static Dictionary<string, FolderItem> NewItems() => new(StringComparer.Ordinal);

    // Navigation

    private void Navigate(Location target, TabViewState leaving, TabViewState restore)
    {
        if (target.Equals(_current))
        {
            StopPending();
            Reread();
        }
        else
        {
            Start(target, Step.Open, leaving, restore);
        }
    }

    private void Travel(Stack<Entry> entries, Step step, TabViewState leaving)
    {
        if (entries.TryPeek(out var entry))
            Start(entry.Location, step, leaving, entry.View);
    }

    private void Start(Location target, Step step, TabViewState leaving, TabViewState restore)
    {
        StopPending();
        var generation = ++_generation;
        var watcher = Context.ActorOf(Props.Create(() => new FolderWatcher(generation, target, _services)));
        _pending = new Navigation(generation, target, step, leaving, restore, watcher);
        _publish(new TabEvent.Loading(target));
    }

    private void StopPending()
    {
        if (_pending is null)
            return;
        Stop(_pending.Watcher);
        Stop(_pending.Loader);
        _pending = null;
    }

    private void Cancel()
    {
        if (_pending is not null)
        {
            StopPending();
            if (_current is null)
                StartWithout($"Opening '{_kept}' was cancelled.");
        }
        else if (_loader is not null)
        {
            StopLoader();
            _isComplete = true;
            ApplyChangesWhileReading();
            StartArranging();
        }

        PublishActivity();
    }

    private void OnWatcherReady(FolderWatcher.Ready ready)
    {
        // Reading starts after watching, so no change can fall between the two.
        if (_pending?.Generation == ready.Generation)
            _pending.Loader = StartLoader(ready.Generation, _pending.Target);
    }

    private IActorRef StartLoader(int generation, Location location) =>
        Context.ActorOf(Props.Create(() => new FolderLoader(generation, location, _services)));

    private void Commit(Navigation navigation)
    {
        _pending = null;
        Stop(_watcher);
        StopLoader();

        if (_current is not null && navigation.Step != Step.Replace)
        {
            var left = new Entry(_current, navigation.Leaving);
            switch (navigation.Step)
            {
                case Step.Open:
                    _back.Push(left);
                    _forward.Clear();
                    break;
                case Step.Back:
                    _back.Pop();
                    _forward.Push(left);
                    break;
                case Step.Forward:
                    _forward.Pop();
                    _back.Push(left);
                    break;
            }
        }

        _current = navigation.Target;
        _watcher = navigation.Watcher;
        _loader = navigation.Loader;
        _watchGeneration = _loadGeneration = navigation.Generation;
        _items = NewItems();
        _changesWhileReading.Clear();
        _isComplete = false;
        _renamed = NoRenames;
        _arrangement = new Arrangement(_services.SortFor(_current), "", _arrangement.ShowHidden);
        _arrangeId++;
        _arranging = _arrangeAgain = false;

        _publish(new TabEvent.Navigated(
            _current, _back.Count > 0, _forward.Count > 0, navigation.Restore, _arrangement.Sort));
        _publish(new TabEvent.Loading(null));
    }

    private void LeaveMissingFolder()
    {
        if (_current is not FolderLocation folder)
            return;
        var generation = _watchGeneration;
        _services.Threads.Run<object>(folder, () =>
        {
            Location parent = folder.Parent;
            while (parent is FolderLocation candidate && !Directory.Exists(candidate.Path))
                parent = candidate.Parent;
            return new FoundParent(generation, parent);
        }).PipeTo(Self);
    }

    // Reading

    private void OnBatch(FolderLoader.Batch batch)
    {
        if (_pending?.Generation == batch.Generation)
            Commit(_pending);
        if (batch.Generation != _loadGeneration)
            return;

        var target = _reread ?? _items;
        foreach (var item in batch.Items)
            target[item.Name] = item;
        if (_reread is null)
            ArrangeSoon();
    }

    private void OnFinished(FolderLoader.Finished finished)
    {
        if (_pending?.Generation == finished.Generation)
        {
            if (finished.Error is { } error)
            {
                Fail(_pending.Target, error);
                return;
            }

            // An empty folder has no batch that would have committed it.
            Commit(_pending);
        }

        if (finished.Generation != _loadGeneration)
            return;

        if (finished.Error is not null)
        {
            var wasReread = _reread is not null;
            StopLoader();
            _rereadAgain = false;
            _publish(new TabEvent.Failed(_current!, finished.Error.Message));
            if (wasReread && finished.Error.Reason != UnavailableReason.AccessDenied)
                LeaveMissingFolder();
        }
        else
        {
            if (_reread is not null)
                _items = _reread;
            StopLoader();
        }

        _isComplete = true;
        ApplyChangesWhileReading();
        ArrangeSoon();
        if (_rereadAgain)
            Reread();
        PublishActivity();
    }

    private void Fail(Location target, FolderUnavailableException error)
    {
        StopPending();

        // This PC comes first, because the start of a navigation removes the message of the one before.
        if (_current is null && _kept is null)
            StartWithout(null);
        _publish(new TabEvent.Failed(target, error.Message));
        if (_current is null && _kept is not null)
            StartWithout(target.Equals(_kept) ? null : $"'{_kept}' is not open.");
        PublishActivity();
    }

    /// <summary>Nothing could be opened yet: shows This PC, or waits at the kept location until the user tries again.</summary>
    /// <param name="reason">Why the kept location is not open, if that has not been published yet.</param>
    private void StartWithout(string? reason)
    {
        if (_kept is null)
            Start(Location.ThisPc, Step.Open, TabViewState.Empty, TabViewState.Empty);
        else if (reason is not null)
            _publish(new TabEvent.Failed(_kept, reason));
    }

    private void Reread()
    {
        if (_current is null)
        {
            if (_kept is not null && _pending is null)
                Start(_kept, Step.Open, TabViewState.Empty, TabViewState.Empty);
            return;
        }

        if (_loader is not null && _reread is not null)
        {
            // Restarting on every change would never finish while a program keeps writing files.
            _rereadAgain = true;
            return;
        }

        StopLoader();
        _rereadAgain = false;
        _reread = NewItems();
        _changesWhileReading.Clear();
        _loadGeneration = ++_generation;
        _loader = StartLoader(_loadGeneration, _current);
        PublishActivity();
    }

    private void StopLoader()
    {
        Stop(_loader);
        _loader = null;
        _reread = null;
        _loadGeneration = 0;
    }

    private void PublishActivity()
    {
        if (_pending is not null)
            _publish(new TabEvent.Loading(_pending.Target));
        else if (_loader is not null)
            _publish(new TabEvent.Loading(null));
        else
            _publish(new TabEvent.Idle());
    }

    private static void Stop(IActorRef? child)
    {
        if (child is not null)
            Context.Stop(child);
    }

    // Changes made while the folder is open

    private void OnChanged(FolderWatcher.Changed changed)
    {
        if (changed.Generation != _watchGeneration)
            return;
        if (_loader is not null)
        {
            _changesWhileReading.Add(changed);
            return;
        }

        Apply(changed);
        ArrangeSoon();
    }

    private void ApplyChangesWhileReading()
    {
        foreach (var changed in _changesWhileReading)
            Apply(changed);
        _changesWhileReading.Clear();
    }

    private void Apply(FolderWatcher.Changed changed)
    {
        foreach (var name in changed.Removed)
            _items.Remove(name);
        foreach (var item in changed.Present)
            _items[item.Name] = item;
        foreach (var (from, to) in changed.Renamed)
            _renamed = _renamed.SetItem(from, to);
    }

    // Sorting and filtering

    /// <summary>For new items: waits for a running sort, so that something is shown while many batches arrive.</summary>
    private void ArrangeSoon()
    {
        if (_arranging)
            _arrangeAgain = true;
        else
            StartArranging();
    }

    /// <summary>For a changed order or filter: makes the result of a running sort obsolete.</summary>
    private void StartArranging()
    {
        if (_current is null)
            return;

        var id = ++_arrangeId;
        var items = _items.Values.ToArray();
        var arrangement = _arrangement;
        var complete = _isComplete;
        var renamed = _renamed;
        var arranger = _services.Arranger;
        _arranging = true;
        _arrangeAgain = false;
        Task.Run(() => arranger.Arrange(items, arrangement)).PipeTo(
            Self,
            success: shown => new Arranged(id, shown, complete, renamed),
            failure: error => new ArrangeFailed(id, error));
    }

    private void OnArranged(Arranged arranged)
    {
        if (arranged.Id != _arrangeId)
            return;
        _arranging = false;
        if (ReferenceEquals(arranged.Renamed, _renamed))
            _renamed = NoRenames;
        _publish(new TabEvent.Items(arranged.Items, arranged.Renamed, arranged.IsComplete));
        if (_arrangeAgain)
            StartArranging();
    }
}
