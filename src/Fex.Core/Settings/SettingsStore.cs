using Fex.Core.Navigation;

namespace Fex.Core.Settings;

/// <summary>
/// All remembered state, shared by every window. Safe to use from any thread. Changes apply at once and are
/// written shortly after; disposing writes what is still outstanding.
/// </summary>
public sealed class SettingsStore : IPinnedFolders, IDisposable
{
    private const int MaxSavedViews = 1000;
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);

    private readonly Lock _lock = new();
    private readonly Lock _saveLock = new();
    private readonly JsonFile<AppSettings> _settingsFile;
    private readonly JsonFile<FolderViews> _viewsFile;
    private readonly OrderedDictionary<string, SavedView> _views;
    private readonly Timer _timer;
    private AppSettings _settings;
    private IReadOnlyList<FolderLocation> _pins;
    private bool _unsaved;

    /// <param name="firstPins">Quick access folders for the first start.</param>
    public SettingsStore(string folder, Func<IEnumerable<string>> firstPins)
    {
        _settingsFile = new(Path.Combine(folder, "settings.json"), SettingsJson.Default.AppSettings);
        _viewsFile = new(Path.Combine(folder, "views.json"), SettingsJson.Default.FolderViews);
        _timer = new Timer(_ => Save());

        _settings = _settingsFile.Load();
        if (_settings.Pins is null)
        {
            _settings = _settings with { Pins = [.. firstPins()] };
            SaveSoon();
        }

        _pins = Parse(_settings.Pins!);
        _views = new(StringComparer.OrdinalIgnoreCase);

        // A file changed by hand can contain null anywhere.
        foreach (var view in _viewsFile.Load().Views.Where(v => v is { Address: not null, View.Columns: not null }))
            _views[view.Address] = view;
    }

    /// <summary>Raised on the thread that made the change.</summary>
    public event Action? Changed;

    public event Action? PinsChanged;

    public AppSettings Current
    {
        get
        {
            lock (_lock)
                return _settings;
        }
    }

    public IReadOnlyList<FolderLocation> Pins
    {
        get
        {
            lock (_lock)
                return _pins;
        }
    }

    public void Update(Func<AppSettings, AppSettings> change)
    {
        lock (_lock)
        {
            var changed = change(_settings) with { Pins = _settings.Pins };
            if (changed == _settings)
                return;
            _settings = changed;
        }

        SaveSoon();
        Changed?.Invoke();
    }

    public void Pin(FolderLocation folder) =>
        ChangePins(pins => pins.Contains(folder) ? pins : [.. pins, folder]);

    /// <summary>Adds the folders that are not pinned yet at the end.</summary>
    public void Pin(IReadOnlyList<FolderLocation> folders) =>
        ChangePins(pins => folders.All(pins.Contains) ? pins : [.. pins.Union(folders)]);

    /// <summary>Puts the folders in front of the pin that is now at the index. Pinned ones move there.</summary>
    public void PinAt(int index, IReadOnlyList<FolderLocation> folders) =>
        ChangePins(pins =>
        {
            IReadOnlyList<FolderLocation> changed =
            [
                .. pins.Take(index).Except(folders),
                .. folders.Distinct(),
                .. pins.Skip(index).Except(folders),
            ];
            return changed.SequenceEqual(pins) ? pins : changed;
        });

    public void Unpin(FolderLocation folder) => Unpin([folder]);

    public void Unpin(IReadOnlyList<FolderLocation> folders) =>
        ChangePins(pins => pins.Any(folders.Contains) ? [.. pins.Except(folders)] : pins);

    public bool AreHooksApproved(string root) => Current.HookRepositories.Contains(root, StringComparer.OrdinalIgnoreCase);

    public void ApproveHooks(string root, bool approved) => Update(s =>
        s.HookRepositories.Contains(root, StringComparer.OrdinalIgnoreCase) == approved ? s : s with
        {
            HookRepositories =
            [
                .. s.HookRepositories.Where(r => !r.Equals(root, StringComparison.OrdinalIgnoreCase)),
                .. approved ? [root] : (IEnumerable<string>)[],
            ],
        });

    /// <summary>Does not raise <see cref="Changed"/>, because no window shows it.</summary>
    public void HideInJumpList(IReadOnlyList<string> paths)
    {
        lock (_lock)
        {
            if (_settings.JumpListHidden.SequenceEqual(paths))
                return;
            _settings = _settings with { JumpListHidden = paths };
        }

        SaveSoon();
    }

    public FolderView ViewOf(Location location)
    {
        lock (_lock)
            return _views.TryGetValue(location.Address, out var saved) ? saved.View : FolderView.Default;
    }

    public void Remember(Location location, FolderView view)
    {
        lock (_lock)
        {
            // Removing first moves the entry to the end, so the oldest ones are dropped.
            _views.Remove(location.Address);
            _views[location.Address] = new SavedView(location.Address, view);
        }

        SaveSoon();
    }

    public void Dispose()
    {
        _timer.Dispose();
        Save();
    }

    private static List<FolderLocation> Parse(IEnumerable<string> paths) =>
        [.. paths
            .Select(p => LocationParser.TryParse(p, out var location, out _) ? location as FolderLocation : null)
            .OfType<FolderLocation>()
            .Distinct()];

    private void ChangePins(Func<IReadOnlyList<FolderLocation>, IReadOnlyList<FolderLocation>> change)
    {
        lock (_lock)
        {
            var changed = change(_pins);
            if (ReferenceEquals(changed, _pins))
                return;
            _pins = changed;
            var paths = changed.Select(p => p.Path).ToList();
            _settings = _settings with { Pins = paths, JumpListHidden = Pinned(_settings.JumpListHidden, paths) };
        }

        SaveSoon();
        PinsChanged?.Invoke();
    }

    /// <summary>Those of the hidden folders that are still pinned. Unpinning a folder is how the user brings it back.</summary>
    private static IReadOnlyList<string> Pinned(IReadOnlyList<string> hidden, List<string> pins) =>
        [.. hidden.Where(h => pins.Contains(h, StringComparer.OrdinalIgnoreCase))];

    private void SaveSoon()
    {
        lock (_lock)
            _unsaved = true;
        _timer.Change(SaveDelay, Timeout.InfiniteTimeSpan);
    }

    private void Save()
    {
        lock (_saveLock)
        {
            AppSettings settings;
            FolderViews views;
            lock (_lock)
            {
                if (!_unsaved)
                    return;
                _unsaved = false;
                settings = _settings;
                views = new FolderViews { Views = [.. _views.Values.TakeLast(MaxSavedViews)] };
            }

            _settingsFile.Save(settings);
            _viewsFile.Save(views);
        }
    }
}
