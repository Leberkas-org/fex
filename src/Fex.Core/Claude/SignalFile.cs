namespace Fex.Core.Claude;

/// <summary>A file that sessions started by this app write to when their state changes. Only the change counts, not its content.</summary>
public sealed class SignalFile : IDisposable
{
    private readonly FileSystemWatcher? _watcher;

    /// <param name="changed">Called on any thread, possibly several times for one change.</param>
    public SignalFile(string path, Action changed)
    {
        try
        {
            var folder = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(folder);
            _watcher = new(folder, Path.GetFileName(path)) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
            _watcher.Changed += (_, _) => changed();
            _watcher.Created += (_, _) => changed();
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Changes are then only found by asking regularly.
        }
    }

    public void Dispose() => _watcher?.Dispose();
}
