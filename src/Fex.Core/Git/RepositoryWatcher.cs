using System.ComponentModel;

namespace Fex.Core.Git;

[Flags]
internal enum RepositoryChange
{
    None,

    /// <summary>Branches, the current commit, or an operation that began or ended.</summary>
    Branches = 1,

    /// <summary>Files, or what is staged.</summary>
    Files = 2,
    All = Branches | Files,
}

/// <summary>
/// Reports changes of a repository, merged. Watches the root with everything in it: watching the .git folder instead would
/// keep Windows from renaming the root.
/// </summary>
internal sealed class RepositoryWatcher : IDisposable
{
    private static readonly TimeSpan MergeTime = TimeSpan.FromMilliseconds(150);

    private readonly GitFolders _folders;
    private readonly Action<RepositoryChange> _report;
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly Timer _timer;
    private int _changes;

    /// <param name="report">Called on any thread.</param>
    public RepositoryWatcher(GitFolders folders, Action<RepositoryChange> report)
    {
        _folders = folders;
        _report = report;
        _timer = new Timer(_ => Flush());
        Watch(folders.Root);

        // Worktrees and submodules have their branches somewhere else.
        if (!Paths.IsSameOrInside(folders.CommonFolder, folders.Root))
            Watch(folders.CommonFolder);
    }

    private void Watch(string folder)
    {
        FileSystemWatcher? watcher = null;
        try
        {
            watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                InternalBufferSize = 64 * 1024,
            };
            watcher.Created += (_, e) => OnChanged(e.FullPath);
            watcher.Deleted += (_, e) => OnChanged(e.FullPath);
            watcher.Changed += (_, e) => OnChanged(e.FullPath);
            watcher.Renamed += (_, e) =>
            {
                OnChanged(e.OldFullPath);
                OnChanged(e.FullPath);
            };
            watcher.Error += (_, _) => Add(RepositoryChange.All);
            watcher.EnableRaisingEvents = true;
            _watchers.Add(watcher);
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException or Win32Exception)
        {
            // Some shares do not support notifications. The user can still refresh.
            watcher?.Dispose();
        }
    }

    private void OnChanged(string path) => Add(Classify(_folders, path));

    internal void Add(RepositoryChange change)
    {
        // Only the first change starts the timer, so that constant changes cannot postpone the report.
        if (change != RepositoryChange.None && Interlocked.Or(ref _changes, (int)change) == 0)
        {
            try
            {
                _timer.Change(MergeTime, Timeout.InfiniteTimeSpan);
            }
            catch (ObjectDisposedException)
            {
                // A last notification can arrive after the end.
            }
        }
    }

    private void Flush() => _report((RepositoryChange)Interlocked.Exchange(ref _changes, 0));

    internal static RepositoryChange Classify(GitFolders folders, string path)
    {
        if (Paths.IsSameOrInside(path, folders.GitFolder))
            return ClassifyOwn(Relative(path, folders.GitFolder));
        if (Paths.IsSameOrInside(path, folders.CommonFolder))
            return ClassifyOwn(Relative(path, folders.CommonFolder));
        return Relative(path, folders.Root) == ".git" ? RepositoryChange.None : RepositoryChange.Files;
    }

    private static string Relative(string path, string folder) => path.Length <= folder.Length ? "" : path[(folder.Length + 1)..];

    private static RepositoryChange ClassifyOwn(string name)
    {
        if (name.Length == 0 || name.EndsWith(".lock", StringComparison.OrdinalIgnoreCase))
            return RepositoryChange.None;
        var first = name.Split('\\', 2)[0];
        return first switch
        {
            "HEAD" or "refs" or "packed-refs" or "config" or "config.worktree" or "reftable"
                or "MERGE_HEAD" or "CHERRY_PICK_HEAD" or "REVERT_HEAD" or "rebase-merge" or "rebase-apply" => RepositoryChange.All,
            "index" or "info" => RepositoryChange.Files,

            // The commit that is checked out in a submodule counts as a change here.
            "modules" when name.EndsWith(@"\HEAD", StringComparison.Ordinal) => RepositoryChange.Files,
            _ => RepositoryChange.None,
        };
    }

    public void Dispose()
    {
        foreach (var watcher in _watchers)
            watcher.Dispose();
        _timer.Dispose();
    }
}
