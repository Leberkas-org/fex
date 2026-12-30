using Fex.Core.Settings;

namespace Fex.Core.JumpList;

/// <summary>Keeps the menu of the taskbar icon the same as Quick access, without the folders the user removed from it.</summary>
public sealed class JumpListUpdates(SettingsStore settings, IJumpList jumpList) : IDisposable
{
    private static readonly TimeSpan EndLimit = TimeSpan.FromSeconds(1);

    private readonly Lock _lock = new();
    private Task _last = Task.CompletedTask;
    private bool _isStarted;
    private bool _isShown;

    /// <summary>Only used by the updates, which run one after the other.</summary>
    private IReadOnlyList<string> _hidden = [];

    /// <summary>Writes the menu and follows all changes from now on.</summary>
    public void Start()
    {
        lock (_lock)
        {
            _isStarted = true;
            _hidden = settings.Current.JumpListHidden;
            settings.PinsChanged += Update;
            settings.Changed += OnSettingsChanged;
            Update();
        }
    }

    /// <summary>Waits a moment for the last change, because the menu is also used while the app is not running.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (!_isStarted)
                return;
            _isStarted = false;
            settings.PinsChanged -= Update;
            settings.Changed -= OnSettingsChanged;
        }

        _last.Wait(EndLimit);
    }

    private void OnSettingsChanged()
    {
        lock (_lock)
        {
            if (settings.Current.ShowJumpList != _isShown)
                Update();
        }
    }

    /// <summary>
    /// Every change is an update of its own with the pins of that moment. Were they merged, a removed folder that is
    /// unpinned and pinned again would look as if it had been pinned all the time.
    /// </summary>
    private void Update()
    {
        lock (_lock)
        {
            if (!_isStarted)
                return;
            var (pins, isShown) = (settings.Pins, settings.Current.ShowJumpList);
            _isShown = isShown;
            _last = jumpList.Update((removed, slots) =>
            {
                var hidden = _hidden.Concat(removed).ToHashSet(StringComparer.OrdinalIgnoreCase);
                _hidden = [.. pins.Select(p => p.Path).Where(hidden.Contains)];
                settings.HideInJumpList(_hidden);
                return isShown ? [.. pins.Where(p => !hidden.Contains(p.Path)).Take(slots)] : [];
            });
        }
    }
}
