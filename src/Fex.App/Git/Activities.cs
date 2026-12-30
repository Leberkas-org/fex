using Avalonia.Threading;
using Fex.Core.StatusBar;

namespace Fex.App.Git;

/// <summary>The git commands and clones that run noticeably long, for one window.</summary>
public sealed class Activities
{
    private readonly RepositoryModel _model;
    private readonly Clones _clones;
    private readonly DispatcherTimer _delay;
    private bool _isLong;

    public Activities(RepositoryModel model, Clones clones)
    {
        _model = model;
        _clones = clones;

        // Commands that end at once should not make the window flicker.
        _delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _delay.Tick += (_, _) =>
        {
            _delay.Stop();
            _isLong = true;
            Update();
        };
        model.Changed += Update;
        clones.Changed += Update;
    }

    public IReadOnlyList<Activity> Running { get; private set; } = [];

    public event Action? Changed;

    private void Update()
    {
        var running = new List<Activity>();
        if (_model.State?.Running is { } command)
            running.Add(new(command.Title, command.Progress, command.CanCancel ? _model.Cancel : null));
        running.AddRange(_clones.Running.Select(c => new Activity($"Cloning {c.Address.Name}", c.Progress, c.Cancel)));

        if (running.Count == 0)
        {
            _delay.Stop();
            _isLong = false;
        }
        else if (!_isLong && !_delay.IsEnabled)
        {
            _delay.Start();
        }

        if (!_isLong && Running.Count == 0)
            return;
        Running = _isLong ? running : [];
        Changed?.Invoke();
    }

    public void Close()
    {
        _delay.Stop();
        _model.Changed -= Update;
        _clones.Changed -= Update;
    }
}
