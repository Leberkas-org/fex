using Fex.App.Programs;
using Fex.App.Windows;
using Fex.Core.Claude;
using Fex.Windows.Claude;

namespace Fex.App.Claude;

/// <summary>Tells <see cref="ClaudeSessions"/> what happens: in the windows, to the installed program, and in the sessions.</summary>
public sealed class ClaudeTracker : IDisposable
{
    private readonly ClaudeSessions _sessions;
    private readonly ProgramSearch _programs;
    private readonly WindowManager _windows;
    private readonly SessionSettings _settings;
    private readonly Action<Action> _post;
    private SignalFile? _signals;
    private bool _isDisposed;

    public ClaudeTracker(ClaudeSessions sessions, ProgramSearch programs, WindowManager windows, SessionSettings settings, Action<Action> post)
    {
        (_sessions, _programs, _windows, _settings, _post) = (sessions, programs, windows, settings, post);
        programs.Changed += OnProgramsChanged;
        windows.ActivityChanged += OnActivityChanged;
        sessions.Changed += OnSessionsChanged;
    }

    private void OnProgramsChanged() => _sessions.Use(_programs.Console?.ClaudeCode);

    // Between two windows of the app there is a moment in which none is active.
    private void OnActivityChanged() => _post(() =>
    {
        if (_isDisposed)
            return;
        var isActive = _windows.All.Any(w => w.IsActive);
        _sessions.SetActive(isActive);
        Turning.IsActive = isActive;
    });

    private void OnSessionsChanged()
    {
        if (_sessions.IsAvailable)
            _signals ??= new SignalFile(_settings.SignalPath, () => _post(_sessions.Signal));
    }

    public void Dispose()
    {
        _isDisposed = true;
        Turning.IsActive = false;
        _programs.Changed -= OnProgramsChanged;
        _windows.ActivityChanged -= OnActivityChanged;
        _sessions.Changed -= OnSessionsChanged;
        _signals?.Dispose();
        _sessions.Dispose();
    }
}
