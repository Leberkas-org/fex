using Fex.Core.Locations;

namespace Fex.Core.Folders;

public interface IDriveSource
{
    /// <summary>Drive letters and types. Returns at once, even if a drive does not respond.</summary>
    IReadOnlyList<DriveItem> List();

    /// <summary>Adds label and capacity. Can block for a disconnected network drive.</summary>
    DriveItem Read(DriveItem drive);
}

public interface IPinnedFolders
{
    IReadOnlyList<FolderLocation> Pins { get; }

    /// <summary>Raised on any thread.</summary>
    event Action? PinsChanged;
}

/// <summary>Reads every kind of location the app supports.</summary>
public sealed class LocationReader(DiskFolderReader disk, IDriveSource drives, IPinnedFolders pinned, DefaultPins defaults) : IFolderReader
{
    public IEnumerable<IReadOnlyList<FolderItem>> Read(Location location, CancellationToken cancellation) => location switch
    {
        FolderLocation folder => disk.Read(folder, cancellation),
        ThisPcLocation => ReadDrives(cancellation),
        QuickAccessLocation => [ReadPins()],
        _ => throw new ArgumentOutOfRangeException(nameof(location)),
    };

    private List<FolderItem> ReadPins()
    {
        // Two pinned folders can share a name, but item names must be unique.
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return [.. pinned.Pins.Select(pin =>
            defaults.ItemFor(pin, used.Add(pin.DisplayName) ? pin.DisplayName : $"{pin.DisplayName} ({pin.Path})"))];
    }

    private IEnumerable<IReadOnlyList<FolderItem>> ReadDrives(CancellationToken cancellation)
    {
        var all = drives.List();
        yield return all;

        // Each drive is asked on its own thread so that one that does not respond delays no other.
        var pending = all
            .Select(d => Task.Factory.StartNew(
                () => drives.Read(d), cancellation, TaskCreationOptions.LongRunning, TaskScheduler.Default))
            .ToList();
        while (pending.Count > 0)
        {
            var index = Task.WaitAny([.. pending], cancellation);
            var finished = pending[index];
            pending.RemoveAt(index);
            if (finished.IsCompletedSuccessfully)
                yield return [finished.Result];
        }
    }
}

public sealed class SystemDrives : IDriveSource
{
    public IReadOnlyList<DriveItem> List() =>
        [.. DriveInfo.GetDrives().Select(d => new DriveItem(d.Name.TrimEnd('\\'), d.Name, d.DriveType, false, 0, 0))];

    public DriveItem Read(DriveItem drive)
    {
        try
        {
            var info = new DriveInfo(drive.Path);
            if (!info.IsReady)
                return drive;
            return drive with { IsReady = true, Label = info.VolumeLabel, Free = info.AvailableFreeSpace, Total = info.TotalSize };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return drive;
        }
    }
}
