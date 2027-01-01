using Akka.Actor;
using Fex.Core.Files;
using Fex.Core.Navigation;

namespace Fex.Core.Git;

/// <summary>One view of a repository. Disposing it stops the work that nobody else needs.</summary>
public interface IRepositorySession : IDisposable
{
    /// <summary>Tells what is visible. Hidden parts are not read.</summary>
    void Show(RepositoryParts parts);

    void Refresh();

    /// <summary>Adds older commits to the history.</summary>
    void LoadMore();

    /// <exception cref="GitException" />
    Task<GitCommitDetails> ReadDetails(string commit, CancellationToken cancellation);

    /// <exception cref="GitException" />
    Task<VersionHistory> ReadVersionHistory(string commit, CancellationToken cancellation);

    /// <param name="answer">What the user said after <see cref="GitResult.AskAboutHooks"/>.</param>
    Task<GitResult> Run(GitCommand command, HookAnswer answer = HookAnswer.None);

    /// <summary>Stops a command that waits for a server.</summary>
    void Cancel();
}

public sealed class RepositoryService
{
    private readonly ActorSystem _system;
    private readonly DeviceThreads _threads;
    private readonly GitRunner _runner;
    private readonly IActorRef _repositories;

    /// <param name="repositories">The <see cref="RepositoriesActor"/>.</param>
    internal RepositoryService(ActorSystem system, DeviceThreads threads, GitRunner runner, IActorRef repositories)
    {
        _system = system;
        _threads = threads;
        _runner = runner;
        _repositories = repositories;
    }

    /// <summary>Follows the repository that a folder lies in.</summary>
    /// <param name="publish">
    /// Called on an actor thread, in order. Null if there is no repository, or not any more, or git is not installed.
    /// </param>
    public IRepositorySession Open(FolderLocation folder, Action<RepositoryState?> publish)
    {
        var session = new Session(this, publish);
        _threads.Run(folder, () => GitFolders.Find(folder.Path)).ContinueWith(
            t => session.Begin(t.IsCompletedSuccessfully ? t.Result : null), TaskScheduler.Default);
        return session;
    }

    /// <summary>The root of the repository that a folder lies in, or null.</summary>
    public Task<string?> FindRoot(FolderLocation folder) => _threads.Run(folder, () => GitFolders.Find(folder.Path)?.Root);

    /// <summary>Copies a repository from a server into a new folder.</summary>
    /// <param name="report">Called on any thread with git's latest words.</param>
    public Task<GitResult> Clone(GitAddress address, FolderLocation parent, Action<string> report, CancellationToken cancellation) =>
        Task.Run(() => GitClone.Run(_runner, address.Text, parent.Child(address.Name).Path, report, cancellation), CancellationToken.None);

    private sealed class Session(RepositoryService service, Action<RepositoryState?> publish) : IRepositorySession
    {
        private readonly TaskCompletionSource<GitFolders?> _found = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Lock _lock = new();
        private readonly List<object> _early = [];
        private bool _isDisposed;
        private bool _hasBegun;

        public void Begin(GitFolders? folders)
        {
            lock (_lock)
            {
                if (_isDisposed)
                    return;
                if (folders is not null)
                {
                    service._repositories.Tell(new RepositoriesActor.Open(folders, new RepositoryActor.Subscribe(this, Publish)));
                    foreach (var message in _early)
                        Tell(message);
                }

                _hasBegun = true;
            }

            _found.TrySetResult(folders);
            if (folders is null)
                Publish(null);
        }

        private void Publish(RepositoryState? state)
        {
            if (!Volatile.Read(ref _isDisposed))
                publish(state);
        }

        private void Tell(object message) => service._repositories.Tell(new RepositoriesActor.Forward(this, message));

        private void Send(object message)
        {
            lock (_lock)
            {
                if (_isDisposed)
                    return;
                if (_hasBegun)
                    Tell(message);
                else
                    _early.Add(message);
            }
        }

        public void Show(RepositoryParts parts) => Send(new RepositoryActor.Show(this, parts));

        public void Refresh() => Send(new RepositoryActor.Refresh());

        public void LoadMore() => Send(new RepositoryActor.LoadMore());

        public void Cancel() => Send(new RepositoryActor.Cancel());

        public Task<GitCommitDetails> ReadDetails(string commit, CancellationToken cancellation) =>
            Read(git => GitReader.ReadDetails(git, commit, cancellation), cancellation);

        public Task<VersionHistory> ReadVersionHistory(string commit, CancellationToken cancellation) =>
            Read(git => GitReader.ReadVersionHistory(git, commit, cancellation), cancellation);

        private async Task<T> Read<T>(Func<GitContext, Task<T>> read, CancellationToken cancellation)
        {
            var folders = await _found.Task.WaitAsync(cancellation) ?? throw new GitException("There is no repository here.");

            // Callers are on the UI thread, which has better things to do than reading git's answer.
            return await Task.Run(async () =>
            {
                var git = await service._runner.Open(folders.Root, cancellation);
                return await read(git);
            }, cancellation);
        }

        public async Task<GitResult> Run(GitCommand command, HookAnswer answer)
        {
            if (await _found.Task is null)
                return new GitResult.Failed("There is no repository here.");
            var result = new TaskCompletionSource<GitResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_lock)
            {
                if (_isDisposed)
                    return new GitResult.Cancelled();
                Tell(new RepositoryActor.Run(command, answer, result));
            }

            return await result.Task;
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_isDisposed)
                    return;
                Volatile.Write(ref _isDisposed, true);
                service._repositories.Tell(new RepositoriesActor.Close(this));
            }

            _found.TrySetResult(null);
        }
    }
}

/// <summary>Starts one actor per repository and stops it when nobody shows the repository any more.</summary>
internal sealed class RepositoriesActor : ReceiveActor
{
    public sealed record Open(GitFolders Folders, RepositoryActor.Subscribe Subscribe);

    public sealed record Forward(object Subscriber, object Message);

    public sealed record Close(object Subscriber);

    private readonly Dictionary<string, (IActorRef Actor, HashSet<object> Subscribers)> _repositories = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<object, string> _roots = [];

    /// <summary>A repository that starts from the beginning after an error would have lost those who show it.</summary>
    protected override SupervisorStrategy SupervisorStrategy() => new OneForOneStrategy(_ => Directive.Resume);

    public RepositoriesActor(RepositoryServices services)
    {
        Receive<Open>(m =>
        {
            var root = m.Folders.Root;
            if (!_repositories.TryGetValue(root, out var repository))
            {
                var folders = m.Folders;
                repository = _repositories[root] = (Context.ActorOf(Props.Create(() => new RepositoryActor(folders, services))), []);
            }

            repository.Subscribers.Add(m.Subscribe.Subscriber);
            _roots[m.Subscribe.Subscriber] = root;
            repository.Actor.Tell(m.Subscribe);
        });
        Receive<Forward>(m =>
        {
            if (_roots.TryGetValue(m.Subscriber, out var root))
                _repositories[root].Actor.Tell(m.Message);
            else if (m.Message is RepositoryActor.Run run)
                run.Result.TrySetResult(new GitResult.Cancelled());
        });
        Receive<Close>(m =>
        {
            if (!_roots.Remove(m.Subscriber, out var root))
                return;
            var (actor, subscribers) = _repositories[root];
            subscribers.Remove(m.Subscriber);
            if (subscribers.Count > 0)
            {
                actor.Tell(new RepositoryActor.Unsubscribe(m.Subscriber));
                return;
            }

            _repositories.Remove(root);
            actor.Tell(new RepositoryActor.Leave());
        });
    }
}
