using System.Diagnostics;

namespace Fex.App.Updates;

/// <summary>What to do after the app has ended.</summary>
public enum InstallMode
{
    None,
    Install,
    InstallAndRestart,
}

/// <summary>Keeps the app up to date, for all windows. Belongs to the UI thread.</summary>
public sealed class AppUpdates : IDisposable
{
    /// <summary>Late enough not to compete with the start.</summary>
    public static readonly TimeSpan FirstSearch = TimeSpan.FromSeconds(10);

    public static readonly TimeSpan SearchInterval = TimeSpan.FromHours(6);

    private readonly IUpdater? _updater;
    private readonly RunningWork _work;
    private readonly TimeProvider _time;
    private readonly Action<Action> _post;
    private readonly CancellationTokenSource _cancellation = new();
    private ITimer? _timer;
    private int _isSearching;
    private bool _isWindowsEnding;

    /// <param name="updater">Null if this copy is not to be updated.</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    public AppUpdates(IUpdater? updater, RunningWork work, TimeProvider time, Action<Action> post)
    {
        _updater = updater;
        _work = work;
        _time = time;
        _post = post;
        work.Changed += () =>
        {
            if (Version is not null)
                Changed?.Invoke();
        };
    }

    /// <summary>The version that is ready to install, or null.</summary>
    public string? Version { get; private set; }

    /// <summary>A file or git operation would be interrupted otherwise.</summary>
    public bool CanRestart => Version is not null && !_work.IsAny;

    /// <summary>Decided when the app ends.</summary>
    public InstallMode Mode { get; private set; }

    /// <summary>The look for what an earlier run has downloaded.</summary>
    internal Task FirstLook { get; private set; } = Task.CompletedTask;

    public event Action? Changed;

    /// <summary>The app has to end now. What it remembers of its windows must not change any more.</summary>
    public event Action? Restarting;

    public void Start()
    {
        if (_updater is null || _timer is not null)
            return;
        FirstLook = Task.Run(() => Search(() => Task.FromResult(_updater.FindDownloaded())));
        _timer = _time.CreateTimer(_ => _ = Search(() => _updater.Download(_cancellation.Token)), null, FirstSearch, SearchInterval);
    }

    private async Task Search(Func<Task<string?>> find)
    {
        if (Interlocked.Exchange(ref _isSearching, 1) == 1)
            return;
        try
        {
            if (await find().ConfigureAwait(false) is { } version)
                _post(() => SetReady(version));
        }
        catch (Exception e)
        {
            // Being offline or an unreachable server is nothing the user has to know. The next search may succeed.
            Debug.WriteLine($"No update: {e}");
        }
        finally
        {
            Volatile.Write(ref _isSearching, 0);
        }
    }

    private void SetReady(string version)
    {
        if (Version == version)
            return;
        Version = version;
        Changed?.Invoke();
    }

    public void Restart()
    {
        if (!CanRestart)
            return;
        Mode = InstallMode.InstallAndRestart;
        Restarting?.Invoke();
    }

    /// <summary>Windows shuts down or the user signs out. It would not wait for an installation.</summary>
    public void OnWindowsEnding()
    {
        _isWindowsEnding = true;
        Mode = InstallMode.None;
    }

    public void OnLastWindowClosed()
    {
        if (Mode == InstallMode.None && !_isWindowsEnding && CanRestart)
            Mode = InstallMode.Install;
    }

    /// <summary>Call when nothing is left to do but to end the program.</summary>
    public void InstallAfterExit()
    {
        if (Mode == InstallMode.None)
            return;
        try
        {
            _updater?.InstallAfterExit(restart: Mode == InstallMode.InstallAndRestart);
        }
        catch (Exception e)
        {
            // It is offered again after the next start.
            Debug.WriteLine($"Update not installed: {e}");
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _cancellation.Cancel();
    }
}
