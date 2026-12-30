using Akka.Actor;

namespace Fex.Core.Files;

internal sealed class OperationsActor : ReceiveActor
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
