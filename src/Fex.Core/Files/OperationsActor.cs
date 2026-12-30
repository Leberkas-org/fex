using Akka.Actor;

namespace Fex.Core.Files;

internal sealed class OperationsActor : ReceiveActor, IWithTimers
{
    public sealed record Run(FileOperationRequest Request, TaskCompletionSource<FileOperationResult> Reply);

    public sealed record Undo(TaskCompletionSource<FileOperationResult> Reply);

    /// <param name="Number">Null for an undo.</param>
    private sealed record Finished(
        FileOperationResult Result, int? Number, TaskCompletionSource<FileOperationResult> Reply);

    private sealed record WaitedLongEnough;

    /// <summary>
    /// How long an undo waits for operations that are still running. Files change a moment before Windows reports the end,
    /// and the user means what can be seen. A long operation must not keep them from undoing an earlier one.
    /// </summary>
    private static readonly TimeSpan DefaultUndoWait = TimeSpan.FromSeconds(2);

    private readonly UndoJournal _journal = new();
    private readonly IFileOperationRunner _runner;
    private readonly FileOperationOptions _always;
    private readonly TimeSpan _undoWait;
    private readonly HashSet<int> _running = [];

    /// <summary>What an undo waits for.</summary>
    private readonly HashSet<int> _awaited = [];

    private Undo? _waiting;
    private int _started;
    private bool _undoing;

    public OperationsActor(IFileOperationRunner runner, FileOperationOptions always)
        : this(runner, always, DefaultUndoWait)
    {
    }

    public OperationsActor(IFileOperationRunner runner, FileOperationOptions always, TimeSpan undoWait)
    {
        _runner = runner;
        _always = always;
        _undoWait = undoWait;

        Receive<Run>(m =>
        {
            _running.Add(++_started);
            Start(m.Request, _started, m.Reply);
        });
        Receive<WaitedLongEnough>(_ => EndWait());
        Receive<Undo>(OnUndo);
        Receive<Finished>(OnFinished);
    }

    public ITimerScheduler Timers { get; set; } = null!;

    private static FileOperationResult Nothing(string? error) => new([], error is not null, error);

    private void Start(FileOperationRequest request, int? number, TaskCompletionSource<FileOperationResult> reply) =>
        _runner.Run(request with { Options = request.Options | _always }).PipeTo(
            Self,
            success: result => new Finished(result, number, reply),
            failure: error => new Finished(Nothing(error.Message), number, reply));

    private void OnUndo(Undo undo)
    {
        if (_undoing || _waiting is not null)
        {
            undo.Reply.SetResult(Nothing(null));
            return;
        }

        if (_running.Count == 0)
        {
            BeginUndo(undo);
            return;
        }

        _waiting = undo;
        _awaited.UnionWith(_running);
        Timers.StartSingleTimer(nameof(WaitedLongEnough), new WaitedLongEnough(), _undoWait);
    }

    private void EndWait()
    {
        if (_waiting is not { } undo)
            return;
        _waiting = null;
        _awaited.Clear();
        Timers.Cancel(nameof(WaitedLongEnough));
        BeginUndo(undo);
    }

    private void BeginUndo(Undo undo)
    {
        if (_journal.IsEmpty)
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
        Start(new FileOperationRequest(steps), number: null, undo.Reply);
    }

    private void OnFinished(Finished finished)
    {
        if (finished.Number is not { } number)
        {
            _undoing = false;
            _journal.CompleteUndo(finished.Result);
        }
        else
        {
            _journal.Record(finished.Result);
            _running.Remove(number);
        }

        finished.Reply.SetResult(finished.Result);
        if (finished.Number is { } ended && _awaited.Remove(ended) && _awaited.Count == 0)
            EndWait();
    }
}
