using Akka.Actor;

namespace Fex.Core.Git;

/// <summary>What repository actors need from the rest of the app.</summary>
/// <param name="AreHooksApproved">Whether the user always allows the hooks of this root. Called on any thread.</param>
internal sealed record RepositoryServices(GitRunner Runner, Func<string, bool> AreHooksApproved);

/// <summary>
/// Keeps the state of one repository current for everyone who shows it, and runs its commands one after the other.
/// Reads only what is visible somewhere.
/// </summary>
internal sealed class RepositoryActor : ReceiveActor, IWithTimers
{
    public sealed record Subscribe(object Subscriber, Action<RepositoryState?> Publish);

    public sealed record Unsubscribe(object Subscriber);

    /// <summary>Nobody is left. A command still comes to its end.</summary>
    public sealed record Leave;

    public sealed record Show(object Subscriber, RepositoryParts Parts);

    public sealed record Refresh;

    public sealed record LoadMore;

    public sealed record Run(GitCommand Command, HookAnswer Answer, TaskCompletionSource<GitResult> Result);

    public sealed record Cancel;

    private sealed record Touched(RepositoryChange Change);

    private sealed record Next;

    /// <param name="Error">Null if everything has been read.</param>
    private sealed record HeadRead(
        int Generation, bool IsRepository, GitHead? Head, GitOperation Operation, IReadOnlyList<GitReference> References,
        IReadOnlyList<string> Remotes, string? Origin, string? Error);

    private sealed record HistoryRead(int Generation, bool IsMore, IReadOnlyList<GitCommit> Commits, int Requested, string? Error);

    private sealed record ChangesRead(IReadOnlyList<GitChange> Changes, string? Error);

    private sealed record Progress(object Command, string Text);

    private sealed record ChangesBegin(object Command);

    private sealed record Ended(object Command, GitResult Result);

    private sealed class Subscriber(Action<RepositoryState?> publish)
    {
        public Action<RepositoryState?> Publish => publish;

        public RepositoryParts Parts { get; set; }
    }

    private const int PageSize = 500;
    private static readonly TimeSpan ChangesInterval = TimeSpan.FromSeconds(1);

    private readonly GitFolders _folders;
    private readonly RepositoryServices _services;
    private readonly Dictionary<object, Subscriber> _subscribers = [];
    private readonly CancellationTokenSource _end = new();
    private readonly IActorRef _self;
    private RepositoryState _state;
    private RepositoryWatcher? _watcher;

    private bool _isHeadCurrent, _isReadingHead, _areChangesCurrent, _isReadingChanges;
    private int _headGeneration;
    private DateTime _changesReadAt;

    /// <summary>The history starts here, so that new commits do not move the ones that are loaded later.</summary>
    private IReadOnlyList<string>? _tips;
    private GraphLayout _layout = new();
    private int _historyGeneration;
    private bool _isReadingHistory;
    private bool _wantsMore;
    private CancellationTokenSource? _historyReading;

    private object? _command;
    private bool _isCommandChanging;
    private bool _isLeft, _isGone;
    private CancellationTokenSource? _commandCancellation;

    public RepositoryActor(GitFolders folders, RepositoryServices services)
    {
        _folders = folders;
        _services = services;
        _state = new RepositoryState(folders.Root);
        _self = Self;

        Receive<Subscribe>(m =>
        {
            _subscribers[m.Subscriber] = new Subscriber(m.Publish);
            if (_isGone)
                m.Publish(null);
            else if (_state.Head is not null || _state.Refusal is not null)
                m.Publish(_state);
        });
        Receive<Leave>(_ =>
        {
            _subscribers.Clear();
            _isLeft = true;
            if (_command is null)
                Context.Stop(Self);
        });
        Receive<Unsubscribe>(m => _subscribers.Remove(m.Subscriber));
        Receive<Show>(m =>
        {
            if (_subscribers.TryGetValue(m.Subscriber, out var subscriber))
                subscriber.Parts = m.Parts;
            ReadNext();
        });
        Receive<Touched>(m => OnTouched(m.Change));
        Receive<Refresh>(_ => OnTouched(RepositoryChange.All));
        Receive<Next>(_ => ReadNext());
        Receive<HeadRead>(OnHeadRead);
        Receive<HistoryRead>(OnHistoryRead);
        Receive<ChangesRead>(OnChangesRead);
        Receive<LoadMore>(_ =>
        {
            _wantsMore = _state.History?.HasMore == true;
            ReadNext();
        });

        Receive<Run>(OnRun);
        Receive<Cancel>(_ =>
        {
            if (_state.Running?.CanCancel == true)
                _commandCancellation?.Cancel();
        });
        Receive<Progress>(m =>
        {
            if (m.Command == _command && _state.Running is { } running && running.Progress != m.Text)
                Publish(_state with { Running = running with { Progress = m.Text } });
        });
        Receive<ChangesBegin>(m =>
        {
            if (m.Command != _command || _state.Running is not { } running)
                return;
            _isCommandChanging = true;
            Publish(_state with { Running = running with { CanCancel = false } });
        });
        Receive<Ended>(OnEnded);
    }

    public ITimerScheduler Timers { get; set; } = null!;

    private RepositoryParts Parts => _subscribers.Values.Aggregate(RepositoryParts.None, (parts, s) => parts | s.Parts);

    protected override void PreStart()
    {
        var self = _self;
        var folders = _folders;
        var token = _end.Token;

        // Watching comes before reading, so that no change is missed. Slow shares must not hold up other actors.
        Task.Run(() =>
        {
            var watcher = new RepositoryWatcher(folders, change => self.Tell(new Touched(change)));
            lock (_end)
            {
                if (!token.IsCancellationRequested)
                {
                    Volatile.Write(ref _watcher, watcher);
                    self.Tell(new Next());
                    return;
                }
            }

            watcher.Dispose();
        }, CancellationToken.None);
    }

    protected override void PostStop()
    {
        lock (_end)
            _end.Cancel();
        _watcher?.Dispose();
        _historyReading?.Dispose();
    }

    private void Publish(RepositoryState state)
    {
        _isGone = false;
        _state = state;
        foreach (var subscriber in _subscribers.Values)
            subscriber.Publish(state);
    }

    // Reading

    private void OnTouched(RepositoryChange change)
    {
        if (change.HasFlag(RepositoryChange.Branches))
        {
            _isHeadCurrent = false;
            _headGeneration++;
        }

        if (change.HasFlag(RepositoryChange.Files))
            _areChangesCurrent = false;
        ReadNext();
    }

    /// <summary>Starts everything that is needed, not current and not already being read.</summary>
    private void ReadNext()
    {
        // In the middle of a command, the state would be read again and again and never mean anything.
        if (Volatile.Read(ref _watcher) is null || _isCommandChanging || _isLeft)
            return;
        if (!_isHeadCurrent && !_isReadingHead)
        {
            (_isHeadCurrent, _isReadingHead) = (true, true);
            ReadHead(_headGeneration).PipeTo(_self);
        }

        var parts = Parts;
        if (_state.Head is null)
            return;
        if (parts.HasFlag(RepositoryParts.History) && !_isReadingHistory)
            ReadHistory();
        if (parts.HasFlag(RepositoryParts.Changes) && !_areChangesCurrent && !_isReadingChanges)
            ReadChanges();
    }

    private async Task<HeadRead> ReadHead(int generation)
    {
        try
        {
            var token = _end.Token;
            var git = await _services.Runner.Open(_folders.Root, token);
            if (!await GitReader.IsRepository(git, token))
                return Nothing(false, null);
            var head = await GitReader.ReadHead(git, token);
            var references = await GitReader.ReadReferences(git, token);
            var operation = await Task.Run(_folders.FindOperation, token);
            var origin = git.Settings.Last("remote.origin.url")?.Value;
            return new HeadRead(generation, true, head, operation, references, GitCommands.Remotes(git),
                origin is null ? null : GitMessages.WithoutPasswords(origin), null);
        }
        catch (Exception e) when (e is GitMissingException or OperationCanceledException)
        {
            return Nothing(false, null);
        }
        catch (Exception e) when (e is GitException or IOException or UnauthorizedAccessException)
        {
            // A folder that was renamed or deleted has no state worth a message.
            return Nothing(Directory.Exists(_folders.Root), e.Message);
        }

        HeadRead Nothing(bool isRepository, string? error) => new(generation, isRepository, null, GitOperation.None, [], [], null, error);
    }

    private void OnHeadRead(HeadRead read)
    {
        _isReadingHead = false;
        if (read.Generation == _headGeneration || read.Head is not null)
        {
            if (!read.IsRepository)
                PublishGone();
            else if (read.Error is not null)
                Publish(new RepositoryState(_folders.Root) { Refusal = read.Error, Running = _state.Running });
            else
                Publish(_state with
                {
                    Head = read.Head, Operation = read.Operation, References = read.References, Remotes = read.Remotes,
                    Origin = read.Origin, Refusal = null,
                });
        }

        ReadNext();
    }

    private void PublishGone()
    {
        _isGone = true;
        (_state, _tips) = (new RepositoryState(_folders.Root) { Running = _state.Running }, null);
        foreach (var subscriber in _subscribers.Values)
            subscriber.Publish(null);
    }

    private void ReadHistory()
    {
        IReadOnlyList<string> tips =
        [
            .. _state.References.Select(r => r.Commit).Append(_state.Head!.Commit).OfType<string>()
                .Distinct().Order(StringComparer.Ordinal),
        ];
        var loaded = _state.History?.Commits.Count ?? 0;
        if (_tips is null || !tips.SequenceEqual(_tips))
        {
            // As many as before, so that whoever looks at old commits keeps seeing them.
            _tips = tips;
            _wantsMore = false;
            Start(isMore: false, 0, Math.Max(PageSize, loaded));
        }
        else if (_wantsMore)
        {
            _wantsMore = false;
            Start(isMore: true, loaded, PageSize);
        }

        void Start(bool isMore, int skip, int count)
        {
            _isReadingHistory = true;
            _historyReading?.Dispose();
            _historyReading = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
            ReadCommits(++_historyGeneration, isMore, _tips, skip, count, _historyReading.Token).PipeTo(_self);
        }
    }

    private async Task<HistoryRead> ReadCommits(
        int generation, bool isMore, IReadOnlyList<string> tips, int skip, int count, CancellationToken cancellation)
    {
        try
        {
            var git = await _services.Runner.Open(_folders.Root, cancellation);
            return new HistoryRead(generation, isMore, await GitReader.ReadCommits(git, tips, skip, count, cancellation), count, null);
        }
        catch (Exception e) when (e is GitException or GitMissingException or OperationCanceledException or IOException)
        {
            return new HistoryRead(generation, isMore, [], count, e.Message);
        }
    }

    private void OnHistoryRead(HistoryRead read)
    {
        if (read.Generation != _historyGeneration)
            return;
        _isReadingHistory = false;
        if (read.Error is not null)
        {
            _tips = null;
            Publish(_state with { Problem = read.Error });
            return;
        }

        if (!read.IsMore)
            _layout = new GraphLayout();
        var before = read.IsMore ? _state.History! : GitHistory.Empty;
        Publish(_state with
        {
            Problem = null,
            History = new GitHistory(
                [.. before.Commits, .. read.Commits],
                [.. before.Rows, .. read.Commits.Select(c => _layout.Add(c.Id, c.Parents))],
                read.Commits.Count == read.Requested),
        });
        ReadNext();
    }

    private void ReadChanges()
    {
        var wait = _changesReadAt + ChangesInterval - DateTime.UtcNow;
        if (wait > TimeSpan.Zero)
        {
            // Programs that write many files must not keep git busy all the time.
            if (!Timers.IsTimerActive(nameof(ReadChanges)))
                Timers.StartSingleTimer(nameof(ReadChanges), new Next(), wait);
            return;
        }

        (_areChangesCurrent, _isReadingChanges) = (true, true);
        Read().PipeTo(_self);

        async Task<ChangesRead> Read()
        {
            try
            {
                var git = await _services.Runner.Open(_folders.Root, _end.Token);
                return new ChangesRead(await GitReader.ReadChanges(git, _end.Token), null);
            }
            catch (Exception e) when (e is GitException or GitMissingException or OperationCanceledException or IOException)
            {
                return new ChangesRead([], e.Message);
            }
        }
    }

    private void OnChangesRead(ChangesRead read)
    {
        _isReadingChanges = false;
        _changesReadAt = DateTime.UtcNow;
        if (read.Error is not null)
            Publish(_state with { Problem = read.Error });
        else if (_state.Changes is null || !_state.Changes.SequenceEqual(read.Changes))
            Publish(_state with { Changes = read.Changes, Problem = null });
        ReadNext();
    }

    // Commands

    private void OnRun(Run run)
    {
        if (_command is not null)
        {
            run.Result.TrySetResult(new GitResult.Busy());
            return;
        }

        var command = _command = new object();
        _commandCancellation = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
        Publish(_state with { Running = new RunningCommand(run.Command.Title, "", CanCancel: true) });
        var (self, services, folders, token) = (_self, _services, _folders, _commandCancellation.Token);
        Task.Run(async () =>
        {
            GitResult result = new GitResult.Cancelled();
            try
            {
                var commands = new GitCommands(
                    services.Runner, folders, run.Answer, services.AreHooksApproved(folders.Root), new Monitor(self, command), token);
                result = await commands.Run(run.Command);
            }
            catch (Exception e)
            {
                // Whoever started the command waits for its end, whatever happens.
                result = new GitResult.Failed(e.Message);
            }
            finally
            {
                self.Tell(new Ended(command, result));
                run.Result.TrySetResult(result);
            }
        });
    }

    private void OnEnded(Ended ended)
    {
        if (ended.Command != _command)
            return;
        _command = null;
        _isCommandChanging = false;
        _commandCancellation?.Dispose();
        _commandCancellation = null;
        if (_isLeft)
        {
            Context.Stop(Self);
            return;
        }

        Publish(_state with { Running = null });

        // The next list of changes should not wait, because the user looks at the result of the command.
        _changesReadAt = default;
        OnTouched(RepositoryChange.All);
    }

    private sealed class Monitor(IActorRef actor, object command) : ICommandMonitor
    {
        private long _reported;

        public void Report(string text)
        {
            // Git writes far more lines than anyone can read.
            var now = Environment.TickCount64;
            if (now - Interlocked.Read(ref _reported) < 100)
                return;
            Interlocked.Exchange(ref _reported, now);
            actor.Tell(new Progress(command, text));
        }

        public void BeginChanges() => actor.Tell(new ChangesBegin(command));
    }
}
