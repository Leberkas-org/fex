using Fex.Core.Settings;

namespace Fex.Core.Sessions;

/// <summary>
/// Remembers the open windows. It always saves a snapshot of all of them, taken when it is saved and not when something
/// changed, so states in the middle of a change are never remembered. Belongs to the UI thread; only writing does not.
/// </summary>
public sealed class SessionStore : IDisposable
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);

    private readonly JsonFile<SavedSession> _file;
    private readonly Func<IReadOnlyList<SessionWindow>> _capture;
    private readonly Timer _timer;
    private readonly Lock _saveLock = new();
    private IReadOnlyList<SessionWindow>? _windows;
    private IReadOnlyList<SessionWindow>? _unsaved;
    private bool _due;
    private bool _frozen;
    private bool _disposed;

    /// <param name="capture">The windows that are open now, from front to back. Called on the UI thread.</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    public SessionStore(string folder, Func<IReadOnlyList<SessionWindow>> capture, Action<Action> post)
    {
        _file = new(Path.Combine(folder, "session.json"), SettingsJson.Default.SavedSession);
        _capture = capture;
        _timer = new Timer(_ => post(OnTimer));
    }

    /// <summary>The windows to open when none is open. Changes count again afterwards.</summary>
    public IReadOnlyList<SessionWindow> Resume()
    {
        if (_due)
            Capture();
        _frozen = false;
        return _windows ??= [.. (_file.Load().Windows ?? []).Select(w => w?.Parse()).OfType<SessionWindow>()];
    }

    /// <summary>Call after every change. More changes do not postpone a save that is already due.</summary>
    public void SaveSoon()
    {
        if (_due || _frozen || _disposed)
            return;
        _due = true;
        _timer.Change(SaveDelay, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Remembers what is open now and ignores changes from now on, because the windows are about to close.</summary>
    public void Freeze()
    {
        if (_frozen)
            return;
        Capture();
        _frozen = true;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        if (_due)
            Capture();
        _disposed = true;
        _timer.Dispose();
        Write();
    }

    private void OnTimer()
    {
        if (!_due || _disposed)
            return;
        Capture();
        Task.Run(Write);
    }

    private void Capture()
    {
        _due = false;
        _windows = _capture();
        Volatile.Write(ref _unsaved, _windows);
    }

    private void Write()
    {
        // Taking the snapshot inside of the lock keeps an older one from being written last.
        lock (_saveLock)
        {
            if (Interlocked.Exchange(ref _unsaved, null) is { } windows)
                _file.Save(new SavedSession { Windows = [.. windows.Select(SavedWindow.From)] });
        }
    }
}
