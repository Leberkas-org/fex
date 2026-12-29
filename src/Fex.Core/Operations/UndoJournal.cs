using Fex.Core.Shell;

namespace Fex.Core.Operations;

/// <summary>Remembers what operations really did, so that the latest one can be reversed. Not thread-safe.</summary>
internal sealed class UndoJournal
{
    /// <summary>Enough to notice that something else has changed the item since.</summary>
    private sealed record Stamp(bool IsFolder, long Size, DateTime Modified)
    {
        public static Stamp? Of(string path)
        {
            if (Directory.Exists(path))
                return new Stamp(true, 0, default);
            var file = new FileInfo(path);
            return file.Exists ? new Stamp(false, file.Length, file.LastWriteTimeUtc) : null;
        }
    }

    /// <param name="Now">Where the item is after the operation.</param>
    private sealed record Change(FileStepKind Kind, string Original, string Now, Stamp Stamp);

    private readonly Stack<IReadOnlyList<Change>> _entries = new();
    private IReadOnlyList<Change> _undoing = [];

    public void Record(FileOperationResult result)
    {
        var changes = new List<Change>();
        foreach (var step in result.Steps)
        {
            // A permanent deletion has no result and cannot be undone.
            if (step is { Succeeded: true, Result: { } now } && Stamp.Of(now) is { } stamp)
                changes.Add(new Change(step.Kind, step.Source, now, stamp));
        }

        if (changes.Count > 0)
            _entries.Push(changes);
    }

    public bool IsEmpty => _entries.Count == 0;

    /// <summary>
    /// Takes the latest operation out of the journal. Returns the steps that reverse it, or the reason why that is
    /// not safe, in which case the operation is forgotten so that it does not hide earlier ones.
    /// </summary>
    public (IReadOnlyList<FileStep> Steps, string? Problem) BeginUndo()
    {
        var entry = _entries.Pop();

        // The latest change of an operation is reversed first.
        var changes = entry.Reverse().ToList();
        var problem = changes.Select(FindProblem).FirstOrDefault(p => p is not null);
        _undoing = problem is null ? entry : [];
        return (problem is null ? [.. changes.Select(Reverse)] : [], problem);
    }

    /// <summary>Puts back whatever the undo did not finish, so that it can be tried again.</summary>
    public void CompleteUndo(FileOperationResult undone)
    {
        var done = undone.Steps.Where(s => s.Succeeded).Select(s => s.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var left = _undoing.Where(c => !done.Contains(c.Now)).ToList();
        if (left.Count > 0)
            _entries.Push(left);
        _undoing = [];
    }

    private static FileStep Reverse(Change change) => change.Kind switch
    {
        FileStepKind.Copy or FileStepKind.CreateFolder => new FileStep(FileStepKind.Delete, change.Now),
        FileStepKind.Rename => new FileStep(FileStepKind.Rename, change.Now, Name: Path.GetFileName(change.Original)),
        _ => new FileStep(
            FileStepKind.Move, change.Now, Path.GetDirectoryName(change.Original), Path.GetFileName(change.Original)),
    };

    private static string? FindProblem(Change change)
    {
        var name = Path.GetFileName(change.Kind == FileStepKind.CreateFolder ? change.Now : change.Original);
        var now = Stamp.Of(change.Now);
        if (now is null)
        {
            return change.Kind == FileStepKind.Delete
                ? $"'{name}' is no longer in the Recycle Bin."
                : $"'{change.Now}' no longer exists.";
        }

        switch (change.Kind)
        {
            case FileStepKind.Copy when now != change.Stamp:
                return $"'{change.Now}' was changed after it was copied.";
            case FileStepKind.Copy:
                return null;
            case FileStepKind.CreateFolder:
                return Directory.EnumerateFileSystemEntries(change.Now).Any() ? $"'{change.Now}' is no longer empty." : null;
        }

        var folder = Path.GetDirectoryName(change.Original)!;
        if (!Directory.Exists(folder))
            return $"The original folder '{folder}' no longer exists.";

        // A change of upper and lower case only finds the item itself.
        var sameItem = string.Equals(change.Now, change.Original, StringComparison.OrdinalIgnoreCase);
        return !sameItem && Path.Exists(change.Original) ? $"There is already another '{name}' in '{folder}'." : null;
    }
}
