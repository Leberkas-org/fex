using Fex.Core.Navigation;

namespace Fex.Core.StatusBar;

public sealed record DriveSpace(long Free, long Total);

/// <summary>Null if the drive is not ready. Can take long.</summary>
/// <param name="root">Such as "C:\".</param>
public delegate DriveSpace? ReadDriveSpace(string root);

/// <summary>Keeps the free space of the drive with the open folder current, for one window. Used on the UI thread.</summary>
/// <param name="post">Runs an action on the UI thread.</param>
public sealed class FreeSpace(ReadDriveSpace read, TimeProvider time, Action<Action> post) : IDisposable
{
    /// <summary>The least time between two looks at the same drive.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private Location? _location;
    private int _drive;
    private bool _isResting, _isReading, _isDue;
    private ITimer? _rest;

    /// <summary>Such as "C:\". Null for places without a drive letter.</summary>
    public string? Root { get; private set; }

    /// <summary>Null until it is known.</summary>
    public DriveSpace? Current { get; private set; }

    public event Action? Changed;

    /// <summary>The user has moved. Null if nobody wants to know the space.</summary>
    public void Follow(Location? location)
    {
        var root = location is FolderLocation { IsNetworkPath: false } folder ? Path.GetPathRoot(folder.Path) : null;
        var isSame = Equals(location, _location);
        _location = location;
        if (string.Equals(root, Root, StringComparison.OrdinalIgnoreCase))
        {
            if (!isSame)
                Touch();
            return;
        }

        Forget();
        Root = root;
        if (root is not null)
            Read();
        Changed?.Invoke();
    }

    /// <summary>Files have changed, or the user has entered another folder.</summary>
    public void Touch()
    {
        if (Root is null)
            return;
        if (_isResting || _isReading)
            _isDue = true;
        else
            Read();
    }

    private void Read()
    {
        var (drive, root) = (_drive, Root!);
        (_isResting, _isReading, _isDue) = (true, true, false);
        _rest = time.CreateTimer(_ => post(() => After(drive, () => _isResting = false)), null, Interval, Timeout.InfiniteTimeSpan);
        Task.Run(() =>
        {
            var space = read(root);
            post(() => After(drive, () =>
            {
                _isReading = false;
                if (space == Current)
                    return;
                Current = space;
                Changed?.Invoke();
            }));
        });
    }

    /// <summary>What was begun for another drive no longer counts.</summary>
    private void After(int drive, Action finish)
    {
        if (drive != _drive)
            return;
        finish();
        if (_isResting || _isReading)
            return;
        _rest?.Dispose();
        _rest = null;
        if (_isDue)
            Read();
    }

    private void Forget()
    {
        _drive++;
        _rest?.Dispose();
        _rest = null;
        Current = null;
        (_isResting, _isReading, _isDue) = (false, false, false);
    }

    public void Dispose()
    {
        Forget();
        Root = null;
    }
}
