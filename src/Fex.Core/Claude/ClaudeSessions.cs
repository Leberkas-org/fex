namespace Fex.Core.Claude;

/// <summary>The commands of Claude Code for its sessions.</summary>
public interface IClaudeCode
{
    /// <summary>What it prints about all sessions. Null if it fails.</summary>
    /// <param name="cancel">Also ends the program.</param>
    Task<string?> List(string program, CancellationToken cancel);

    /// <summary>Stops a background session, which keeps its conversation. Returns an error message, or null.</summary>
    Task<string?> Stop(string program, string id);
}

/// <summary>
/// Keeps the sessions current for all windows, while one of them is active. Used on the UI thread. There is never more than one
/// request at a time.
/// </summary>
/// <param name="post">Runs an action on the UI thread.</param>
public sealed class ClaudeSessions(IClaudeCode code, TimeProvider time, Action<Action> post) : IDisposable
{
    /// <summary>A request starts a program that needs a quarter of a second of processor time.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    /// <summary>A signal can come a little before the list shows the change. Several close together need one request.</summary>
    public static readonly TimeSpan SignalDelay = TimeSpan.FromSeconds(1);

    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private const int MaxFailures = 3;

    private TaskCompletionSource _known = new();
    private string? _program;
    private bool _isActive, _isAsking, _isDue, _isSignaled;
    private int _failures, _generation;
    private ITimer? _next;

    /// <summary>Claude Code is installed, and has background sessions that are not turned off.</summary>
    public bool IsAvailable { get; private set; }

    /// <summary>Empty while they are not available.</summary>
    public IReadOnlyList<ClaudeSession> Sessions { get; private set; } = [];

    public event Action? Changed;

    /// <summary>Where Claude Code is installed. Null if it is not.</summary>
    public void Use(string? program)
    {
        if (program == _program)
            return;
        _program = program;
        _generation++;
        (_isAsking, _isDue, _failures) = (false, false, 0);
        Wait(null);
        if (_known.Task.IsCompleted)
            _known = new();
        Show(false, []);
        if (_isActive)
            Ask();
    }

    /// <summary>Whether the user works with this app.</summary>
    public void SetActive(bool isActive)
    {
        if (isActive == _isActive)
            return;
        _isActive = isActive;
        if (isActive)
            Ask();
        else
            Wait(null);
    }

    /// <summary>This app has changed something.</summary>
    public void Refresh()
    {
        if (_isActive)
            Ask();
    }

    /// <summary>A session has reported that something has changed.</summary>
    public void Signal()
    {
        if (!_isActive || _program is null || _isSignaled)
            return;
        if (_isAsking)
            _isDue = true;
        else
            Wait(SignalDelay, isSignaled: true);
    }

    /// <summary>Like <see cref="IsAvailable"/>, but waits for the first answer.</summary>
    public async Task<bool> WhenKnown()
    {
        if (_program is null)
            return false;
        if (!_known.Task.IsCompleted && !_isAsking)
            Ask();
        await _known.Task;
        return IsAvailable;
    }

    /// <summary>Returns an error message, or null.</summary>
    public async Task<string?> Stop(ClaudeSession session)
    {
        if (_program is not { } program || session.Id is not { } id)
            return "The session cannot be stopped.";
        var error = await code.Stop(program, id);
        post(Refresh);
        return error;
    }

    private async void Ask()
    {
        if (_program is not { } program)
            return;
        if (_isAsking)
        {
            _isDue = true;
            return;
        }

        Wait(null);
        (_isAsking, _isDue) = (true, false);
        var generation = _generation;
        IReadOnlyList<ClaudeSession>? sessions = null;
        try
        {
            using var limit = new CancellationTokenSource(Limit, time);
            sessions = await Task.Run(async () => await code.List(program, limit.Token) is { } output ? ClaudeSession.Parse(output) : null);
        }
        catch (Exception)
        {
            // Counts as no answer, like everything else that is no list.
        }

        post(() => OnAnswer(generation, sessions));
    }

    private void OnAnswer(int generation, IReadOnlyList<ClaudeSession>? sessions)
    {
        if (generation != _generation)
            return;
        _isAsking = false;
        _failures = sessions is null ? _failures + 1 : 0;
        if (sessions is not null)
            Show(true, sessions);
        else if (_failures >= MaxFailures)
            Show(false, []);
        _known.TrySetResult();
        if (!_isActive)
            return;
        if (_isDue)
            Ask();
        else
            Wait(Interval);
    }

    private void Show(bool isAvailable, IReadOnlyList<ClaudeSession> sessions)
    {
        if (isAvailable == IsAvailable && sessions.SequenceEqual(Sessions))
            return;
        (IsAvailable, Sessions) = (isAvailable, sessions);
        Changed?.Invoke();
    }

    /// <param name="delay">Null to ask no more.</param>
    private void Wait(TimeSpan? delay, bool isSignaled = false)
    {
        _next?.Dispose();
        _next = null;
        _isSignaled = isSignaled;
        if (delay is not { } due)
            return;
        ITimer? timer = null;
        timer = _next = time.CreateTimer(_ => post(() =>
        {
            // It may have been replaced after it had rung.
            if (ReferenceEquals(timer, _next))
                Ask();
        }), null, due, Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        _generation++;
        _program = null;
        Wait(null);
    }
}
