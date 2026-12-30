using System.ComponentModel;

namespace Fex.Core.Solutions;

/// <summary>
/// Reports that a solution has to be read again, once for several changes. Create it before reading, so that no change in
/// between is missed. Watches the folder of the solution with everything
/// below it, because watching folders below would keep Windows from renaming it.
/// </summary>
public sealed class SolutionWatcher : IDisposable
{
    private static readonly TimeSpan MergeTime = TimeSpan.FromMilliseconds(150);

    private readonly string _root;
    private readonly Timer _timer;
    private readonly FileSystemWatcher? _watcher;
    private volatile Wanted? _wanted;
    private int _isWaiting;

    /// <summary>What was read, and the folders below the solution that lead there.</summary>
    private sealed record Wanted(IReadOnlySet<string> Files, IReadOnlySet<string> Folders);

    /// <summary>Blocks while the folder is opened.</summary>
    /// <param name="solution">Path of the .slnx file.</param>
    /// <param name="report">Called on any thread.</param>
    public SolutionWatcher(string solution, Action report)
    {
        _root = Path.GetDirectoryName(solution)!;
        _timer = new Timer(_ =>
        {
            Volatile.Write(ref _isWaiting, 0);
            report();
        });
        try
        {
            _watcher = new FileSystemWatcher(_root)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                InternalBufferSize = 64 * 1024,
            };
            _watcher.Changed += (_, e) => OnChanged(e.FullPath, isSameName: true);
            _watcher.Created += (_, e) => OnChanged(e.FullPath);
            _watcher.Deleted += (_, e) => OnChanged(e.FullPath);
            _watcher.Renamed += (_, e) =>
            {
                OnChanged(e.OldFullPath);
                OnChanged(e.FullPath);
            };
            _watcher.Error += (_, _) => Report();
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException or Win32Exception)
        {
            // Some shares do not support notifications. The user can still refresh.
            _watcher?.Dispose();
        }
    }

    /// <summary>From now on, only what was read for the solution counts.</summary>
    public void Watch(Solution solution)
    {
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in solution.Files)
        {
            var folder = Path.GetDirectoryName(file);
            while (folder is not null && folder.Length > _root.Length && folders.Add(folder))
                folder = Path.GetDirectoryName(folder);
        }

        _wanted = new(solution.Files, folders);
    }

    private void OnChanged(string path, bool isSameName = false)
    {
        if (Matters(path, isSameName))
            Report();
    }

    /// <summary>Does not touch the disk, because a build changes thousands of files.</summary>
    /// <param name="isSameName">Only the content has changed. Folders report that for every file in them.</param>
    private bool Matters(string path, bool isSameName)
    {
        if (_wanted is not { } wanted)
            return !IsOutput(path) && Path.GetExtension(path).ToLowerInvariant() is ".slnx" or ".csproj" or ".fsproj" or ".vbproj" or ".props" or ".targets" or ".json";
        return wanted.Files.Contains(path)
            || !isSameName && (wanted.Folders.Contains(path) || path.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase) && !IsOutput(path));
    }

    private bool IsOutput(string path) => path[_root.Length..].Split('\\').Any(p =>
        p.Equals("bin", StringComparison.OrdinalIgnoreCase) || p.Equals("obj", StringComparison.OrdinalIgnoreCase));

    private void Report()
    {
        // Only the first change starts the timer, so that constant changes cannot postpone the report.
        if (Interlocked.Exchange(ref _isWaiting, 1) != 0)
            return;
        try
        {
            _timer.Change(MergeTime, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // A last notification can arrive after the end.
        }
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _timer.Dispose();
    }
}
