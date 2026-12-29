using Akka.Actor;
using Fex.Core.Folders;
using Fex.Core.Locations;

namespace Fex.Core.Tabs;

/// <summary>
/// Watches one location and reports merged changes to its parent. Reports <see cref="Reread"/> when changes
/// cannot be tracked one by one, and <see cref="Gone"/> when the folder no longer exists.
/// </summary>
internal sealed class FolderWatcher : ReceiveActor, IWithTimers
{
    /// <summary>Changes from now on are not missed. Also sent when the location cannot be watched.</summary>
    public sealed record Ready(int Generation);

    public sealed record Changed(
        int Generation,
        IReadOnlyList<FolderItem> Present,
        IReadOnlyList<string> Removed,
        IReadOnlyDictionary<string, string> Renamed);

    public sealed record Reread(int Generation);

    public sealed record Gone(int Generation);

    private sealed record Touched(string Name, string? OldName);

    private sealed record Overflow;

    private sealed record Started;

    private sealed record Flush;

    private sealed record Check;

    private sealed record CheckedFolder(bool Exists);

    private const int MaxTrackedNames = 500;
    private static readonly TimeSpan MergeTime = TimeSpan.FromMilliseconds(60);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(2);

    private readonly int _generation;
    private readonly Location _location;
    private readonly TabServices _services;
    private readonly WatchHandle _handle = new();
    private readonly IActorRef _parent = Context.Parent;
    private HashSet<string> _touched = new(StringComparer.Ordinal);
    private Dictionary<string, string> _renamed = new(StringComparer.Ordinal);
    private bool _overflowed;
    private bool _flushing;
    private bool _checking;
    private string _drives = "";

    public FolderWatcher(int generation, Location location, TabServices services)
    {
        _generation = generation;
        _location = location;
        _services = services;

        Receive<Started>(_ => _parent.Tell(new Ready(_generation)));
        Receive<Touched>(OnTouched);
        Receive<Overflow>(_ =>
        {
            _overflowed = true;
            ScheduleFlush();
        });
        Receive<Flush>(_ => OnFlush());
        Receive<Changed>(changed =>
        {
            _flushing = false;
            _parent.Tell(changed);
            if (_touched.Count > 0 || _overflowed)
                ScheduleFlush();
        });
        Receive<Check>(_ => OnCheck());
        Receive<CheckedFolder>(result =>
        {
            _checking = false;
            if (!result.Exists)
                _parent.Tell(new Gone(_generation));
        });
    }

    public ITimerScheduler Timers { get; set; } = null!;

    protected override void PreStart()
    {
        var self = Self;
        switch (_location)
        {
            case FolderLocation folder:
                _services.Threads
                    .Run(folder, () => _handle.Set(Watch(folder, self)))
                    .ContinueWith(_ => self.Tell(new Started()), TaskScheduler.Default);
                Timers.StartPeriodicTimer("check", new Check(), CheckInterval);
                break;

            case ThisPcLocation:
                _drives = DriveList();
                self.Tell(new Started());
                Timers.StartPeriodicTimer("check", new Check(), CheckInterval);
                break;

            default:
                void OnPinsChanged() => self.Tell(new Overflow());
                _services.Pinned.PinsChanged += OnPinsChanged;
                _handle.Set(new Unsubscriber(() => _services.Pinned.PinsChanged -= OnPinsChanged));
                self.Tell(new Started());
                break;
        }
    }

    protected override void PostStop() => _handle.Dispose();

    private static FileSystemWatcher? Watch(FolderLocation folder, IActorRef self)
    {
        FileSystemWatcher? watcher = null;
        try
        {
            watcher = new FileSystemWatcher(folder.Path)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Attributes
                    | NotifyFilters.Size | NotifyFilters.LastWrite,
                InternalBufferSize = 64 * 1024,
            };
            watcher.Created += (_, e) => self.Tell(new Touched(e.Name!, null));
            watcher.Deleted += (_, e) => self.Tell(new Touched(e.Name!, null));
            watcher.Changed += (_, e) => self.Tell(new Touched(e.Name!, null));
            watcher.Renamed += (_, e) =>
            {
                if (e.Name is not null)
                    self.Tell(new Touched(e.Name, e.OldName));
            };
            watcher.Error += (_, _) =>
            {
                self.Tell(new Overflow());
                self.Tell(new Check());
            };
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // Some shares and file systems do not support notifications. The user can still refresh.
            watcher?.Dispose();
            return null;
        }
    }

    private void OnTouched(Touched touched)
    {
        if (touched.OldName is { } old)
        {
            // A rename of a renamed item counts as one rename of the original name.
            var original = _renamed.FirstOrDefault(r => r.Value == old).Key ?? old;
            _renamed[original] = touched.Name;
            _touched.Add(old);
        }

        _touched.Add(touched.Name);
        if (_touched.Count > MaxTrackedNames)
            _overflowed = true;
        ScheduleFlush();
    }

    private void ScheduleFlush()
    {
        if (!_flushing && !Timers.IsTimerActive("flush"))
            Timers.StartSingleTimer("flush", new Flush(), MergeTime);
    }

    private void OnFlush()
    {
        var touched = _touched;
        var renamed = _renamed;
        _touched = new(StringComparer.Ordinal);
        _renamed = new(StringComparer.Ordinal);

        if (_overflowed || _location is not FolderLocation folder)
        {
            _overflowed = false;
            _parent.Tell(new Reread(_generation));
            return;
        }

        _flushing = true;
        var generation = _generation;
        _services.Threads.Run(folder, () =>
        {
            var present = new List<FolderItem>();
            var removed = new List<string>();
            foreach (var name in touched)
            {
                if (DiskFolderReader.ReadItem(folder, name) is { } item)
                    present.Add(item);
                else
                    removed.Add(name);
            }

            return new Changed(generation, present, removed, renamed);
        }).PipeTo(Self);
    }

    private void OnCheck()
    {
        if (_location is ThisPcLocation)
        {
            var drives = DriveList();
            if (drives != _drives)
                _parent.Tell(new Reread(_generation));
            _drives = drives;
            return;
        }

        // A renamed or unplugged folder does not always raise a notification.
        if (_checking || _location is not FolderLocation folder)
            return;
        _checking = true;
        _services.Threads.Run(folder, () => new CheckedFolder(Directory.Exists(folder.Path))).PipeTo(Self);
    }

    private string DriveList() => string.Join(',', _services.Drives.List().Select(d => d.Name + d.Type));

    private sealed class Unsubscriber(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    /// <summary>Closes the watch even if it is opened only after the actor has stopped.</summary>
    private sealed class WatchHandle : IDisposable
    {
        private IDisposable? _watch;
        private bool _disposed;

        public bool Set(IDisposable? watch)
        {
            lock (this)
            {
                if (!_disposed)
                {
                    _watch = watch;
                    return true;
                }
            }

            watch?.Dispose();
            return false;
        }

        public void Dispose()
        {
            IDisposable? watch;
            lock (this)
            {
                _disposed = true;
                watch = _watch;
            }

            watch?.Dispose();
        }
    }
}
