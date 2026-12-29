using Akka.Actor;
using Fex.Core.Folders;
using Fex.Core.Locations;
using Fex.Core.Shell;

namespace Fex.Core.Operations;

/// <summary>Everything the app does to files. Every operation can be undone, except a permanent deletion.</summary>
public interface IFileOperations
{
    Task<FileOperationResult> Run(FileOperationRequest request);

    /// <summary>Reverses the latest operation. The error says why it was not possible.</summary>
    Task<FileOperationResult> Undo();
}

/// <remarks>The operations themselves run side by side; the actor only keeps the journal in order.</remarks>
public sealed class FileOperations(ActorSystem system, IFileOperationRunner runner, FileOperationOptions always = FileOperationOptions.None)
    : IFileOperations
{
    private readonly IActorRef _actor = system.ActorOf(Props.Create(() => new OperationsActor(runner, always)), "operations");

    public Task<FileOperationResult> Run(FileOperationRequest request) =>
        Ask(reply => new OperationsActor.Run(request, reply));

    public Task<FileOperationResult> Undo() => Ask(reply => new OperationsActor.Undo(reply));

    private Task<FileOperationResult> Ask(Func<TaskCompletionSource<FileOperationResult>, object> message)
    {
        // An operation can wait for the user for hours, so there is no time limit as Akka's own Ask would have.
        var reply = new TaskCompletionSource<FileOperationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _actor.Tell(message(reply));
        return reply.Task;
    }

    private sealed class OperationsActor : ReceiveActor
    {
        public sealed record Run(FileOperationRequest Request, TaskCompletionSource<FileOperationResult> Reply);

        public sealed record Undo(TaskCompletionSource<FileOperationResult> Reply);

        private sealed record Finished(
            FileOperationResult Result, bool IsUndo, TaskCompletionSource<FileOperationResult> Reply);

        private readonly UndoJournal _journal = new();
        private readonly IFileOperationRunner _runner;
        private readonly FileOperationOptions _always;
        private bool _undoing;

        public OperationsActor(IFileOperationRunner runner, FileOperationOptions always)
        {
            _runner = runner;
            _always = always;

            Receive<Run>(m => Start(m.Request, isUndo: false, m.Reply));
            Receive<Undo>(OnUndo);
            Receive<Finished>(OnFinished);
        }

        private static FileOperationResult Nothing(string? error) => new([], error is not null, error);

        private void Start(FileOperationRequest request, bool isUndo, TaskCompletionSource<FileOperationResult> reply) =>
            _runner.Run(request with { Options = request.Options | _always }).PipeTo(
                Self,
                success: result => new Finished(result, isUndo, reply),
                failure: error => new Finished(Nothing(error.Message), isUndo, reply));

        private void OnUndo(Undo undo)
        {
            if (_undoing || _journal.IsEmpty)
            {
                undo.Reply.SetResult(Nothing(null));
                return;
            }

            var (steps, problem) = _journal.BeginUndo();
            if (problem is not null)
            {
                undo.Reply.SetResult(Nothing($"This can't be undone. {problem}"));
                return;
            }

            _undoing = true;
            Start(new FileOperationRequest(steps), isUndo: true, undo.Reply);
        }

        private void OnFinished(Finished finished)
        {
            if (finished.IsUndo)
            {
                _undoing = false;
                _journal.CompleteUndo(finished.Result);
            }
            else
            {
                _journal.Record(finished.Result);
            }

            finished.Reply.SetResult(finished.Result);
        }
    }
}

/// <summary>File names the way Windows checks and numbers them.</summary>
public static class FileNames
{
    private static readonly string[] Reserved =
    [
        "CON", "PRN", "AUX", "NUL",
        .. Enumerable.Range(1, 9).SelectMany(i => new[] { $"COM{i}", $"LPT{i}" }),
    ];

    /// <summary>Explains why Windows would not accept a name, or returns null.</summary>
    public static string? FindProblem(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Enter a name.";
        if (name.AsSpan().ContainsAny("\\/:*?\"<>|"))
            return "A file name can't contain any of these characters: \\ / : * ? \" < > |";
        if (name.Any(char.IsControl))
            return "A file name can't contain control characters.";
        if (name.Trim() is "." or "..")
            return $"'{name}' is not a valid name.";
        return Reserved.Contains(name.Split('.')[0].Trim(), StringComparer.OrdinalIgnoreCase)
            ? $"'{name}' is reserved by Windows."
            : null;
    }

    /// <summary>"New folder", then "New folder (2)" and so on.</summary>
    /// <param name="extension">Added after the number.</param>
    public static string FirstFree(string name, Func<string, bool> isTaken, string extension = "")
    {
        var candidate = name + extension;
        for (var i = 2; isTaken(candidate); i++)
            candidate = $"{name} ({i}){extension}";
        return candidate;
    }

    /// <summary>
    /// Names for renaming several items at once: "Trip (1).jpg", "Trip (2).jpg". The extension of each item is kept, and
    /// numbers that would lead to a taken name are left out.
    /// </summary>
    public static IReadOnlyList<FileStep> RenameAll(IReadOnlyList<FolderItem> items, string name, Func<string, bool> isTaken)
    {
        var steps = new List<FileStep>();
        var number = 0;
        foreach (var item in items)
        {
            var extension = item.IsFolder ? "" : Path.GetExtension(item.Name);
            string candidate;
            do
                candidate = $"{name} ({++number}){extension}";
            while (isTaken(candidate));
            steps.Add(new FileStep(FileStepKind.Rename, item.Path, Name: candidate));
        }

        return steps;
    }

    /// <summary>Copies next to the original get a new name; everywhere else Windows asks.</summary>
    public static FileOperationRequest Transfer(IReadOnlyList<string> paths, FolderLocation target, bool move)
    {
        var sameFolder = paths.Any(p => string.Equals(Path.GetDirectoryName(p), target.Path, StringComparison.OrdinalIgnoreCase));
        return new FileOperationRequest(
            [.. paths.Select(p => new FileStep(move ? FileStepKind.Move : FileStepKind.Copy, p, target.Path))],
            sameFolder && !move ? FileOperationOptions.KeepBoth : FileOperationOptions.None);
    }
}
