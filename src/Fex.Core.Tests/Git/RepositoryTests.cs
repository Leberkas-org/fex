using System.Diagnostics;
using Akka.Actor;
using Akka.TestKit.Xunit;
using Fex.Core.Files;
using Fex.Core.Git;
using Fex.Core.Navigation;

namespace Fex.Core.Tests.Git;

/// <summary>The state that tabs see, with real repositories.</summary>
public sealed class RepositoryTests : TestKit
{
    private readonly GitSandbox _box = new();
    private readonly RepositoryService _service;
    private readonly HashSet<string> _approved = [];

    public RepositoryTests()
        : base("akka.loglevel = WARNING, akka.test.single-expect-default = 30s")
    {
        _service = Create("app", _approved.Contains);
    }

    private RepositoryService Create(string folder, Func<string, bool> areHooksApproved)
    {
        var runner = new GitRunner(Path.Combine(_box.Path, folder), _box.Environment);
        var services = new RepositoryServices(runner, areHooksApproved);
        return new RepositoryService(Sys, new DeviceThreads(), runner, Sys.ActorOf(Props.Create(() => new RepositoriesActor(services))));
    }

    protected override void AfterAll()
    {
        base.AfterAll();
        _box.Dispose();
    }

    private sealed class View(IRepositorySession session) : IDisposable
    {
        private readonly List<RepositoryState?> _states = [];

        public IRepositorySession Session { get; set; } = session;

        public void Add(RepositoryState? state)
        {
            lock (_states)
                _states.Add(state);
        }

        public int Count
        {
            get
            {
                lock (_states)
                    return _states.Count;
            }
        }

        public RepositoryState? Last
        {
            get
            {
                lock (_states)
                    return _states.Count == 0 ? null : _states[^1];
            }
        }

        public async Task<RepositoryState> Until(Func<RepositoryState, bool> condition, string what)
        {
            for (var end = Environment.TickCount64 + 10_000; ; await Task.Delay(20))
            {
                if (Last is { } state && condition(state))
                    return state;
                Assert.True(Environment.TickCount64 < end, $"did not happen: {what}. Problem: {Last?.Problem} {Last?.Refusal}");
            }
        }

        public void Dispose() => Session.Dispose();
    }

    private View Open(string? folder = null, RepositoryParts parts = RepositoryParts.None)
    {
        var view = new View(null!);
        view.Session = _service.Open((FolderLocation)LocationParser.FromPath(folder ?? _box.Repo), view.Add);
        view.Session.Show(parts);
        return view;
    }

    private static string Subjects(RepositoryState state) => string.Join(' ', state.History?.Commits.Select(c => c.Subject) ?? []);

    [Fact]
    public async Task Only_what_is_visible_is_read()
    {
        _box.Init().Commit("a", "one");
        _box.Write("b", "x");
        using var view = Open(_box.Folder(@"repo\sub"));

        var state = await view.Until(s => s.Head is not null, "branch");
        Assert.Equal((_box.Repo, "main"), (state.Root, state.Head!.Name));
        await Task.Delay(300);
        Assert.True(view.Last is { History: null, Changes: null });

        view.Session.Show(RepositoryParts.Changes);
        state = await view.Until(s => s.Changes is not null, "changes");
        Assert.Equal("b", Assert.Single(state.Changes!).Path);
        Assert.Null(state.History);

        view.Session.Show(RepositoryParts.History);
        await view.Until(s => Subjects(s) == "one", "history");
    }

    [Fact]
    public async Task No_repository_and_no_git()
    {
        using var outside = Open(_box.Folder("plain"));
        _box.Init();
        _box.Environment["PATH"] = _box.Folder("empty");
        using var without = Open();

        for (var end = Environment.TickCount64 + 5000; outside.Count == 0 || without.Count == 0; await Task.Delay(20))
            Assert.True(Environment.TickCount64 < end);
        Assert.Null(outside.Last);
        Assert.Null(without.Last);
        Assert.IsType<GitResult.Failed>(await outside.Session.Run(new GitCommand.Fetch()));
    }

    [Fact]
    public async Task Refusal_is_shown_and_ends_when_the_repository_is_repaired()
    {
        _box.Init().Commit("a");
        var config = File.ReadAllText(Path.Combine(_box.Repo, @".git\config"));
        _box.Write(@".git\config", "[broken");
        using var view = Open();

        await view.Until(s => s.Refusal?.Contains("config", StringComparison.Ordinal) == true, "refusal");
        _box.Write(@".git\config", config);
        await view.Until(s => s is { Refusal: null, Head: not null }, "repaired");
    }

    [Fact]
    public async Task Changes_by_other_programs_are_seen()
    {
        _box.Init().Commit("a", "one");
        using var view = Open(parts: RepositoryParts.History | RepositoryParts.Changes);
        await view.Until(s => Subjects(s) == "one" && s.Changes is { Count: 0 }, "start");

        _box.Write("a", "x");
        await view.Until(s => s.Changes is { Count: 1 }, "changed file");
        _box.Commit("b", "two");
        await view.Until(s => Subjects(s) == "two one" && s.Changes is { Count: 0 }, "commit");
        _box.Git(_box.Repo, "switch", "-q", "-c", "other");
        await view.Until(s => s.Head!.Branch == "other", "branch");
        _box.Git(_box.Repo, "remote", "add", "origin", "https://sam:secret@example.com/x.git");
        await view.Until(s => s.Origin == "https://example.com/x.git" && s.Remotes is ["origin"], "remote");
    }

    [Fact]
    public async Task Worktree_sees_its_own_branch_and_commits()
    {
        _box.Init().Commit("a", "one");
        _box.Git(_box.Repo, "worktree", "add", "-q", "../tree");
        var tree = Path.Combine(_box.Path, "tree");
        using var view = Open(tree, RepositoryParts.History);
        await view.Until(s => s.Head!.Branch == "tree" && Subjects(s) == "one", "start");

        _box.Commit("b", "two", tree);
        await view.Until(s => Subjects(s) == "two one", "commit");
        _box.Commit("c", "three");
        await view.Until(s => Subjects(s).Split(' ').Length == 3, "commit in the main folder");
    }

    [Fact]
    public async Task Root_can_be_renamed_while_it_is_watched()
    {
        _box.Init().Commit("a");
        using var view = Open(parts: RepositoryParts.History | RepositoryParts.Changes);
        await view.Until(s => s is { History: not null, Changes: not null }, "start");

        Directory.Move(_box.Repo, _box.Repo + "2");

        Assert.False(Directory.Exists(_box.Repo));
        view.Session.Refresh();
        for (var end = Environment.TickCount64 + 5000; view.Last is not null; await Task.Delay(20))
            Assert.True(Environment.TickCount64 < end, "still shown");
    }

    [Fact]
    public async Task Two_views_share_state_and_commands()
    {
        // A server that never answers.
        using var server = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        server.Start();
        _box.Init().Commit("a");
        _box.Git(_box.Repo, "remote", "add", "origin", $"http://localhost:{((System.Net.IPEndPoint)server.LocalEndpoint).Port}/x");
        using var first = Open();
        using var second = Open(_box.Folder(@"repo\sub"), RepositoryParts.Changes);
        await first.Until(s => s is { Head: not null, Changes: not null }, "first");
        await second.Until(s => s is { Head: not null, Changes: not null }, "second");

        var fetch = first.Session.Run(new GitCommand.Fetch());
        await second.Until(s => s.Running is { Title: "Fetching", CanCancel: true }, "command in the other view");
        Assert.IsType<GitResult.Busy>(await second.Session.Run(new GitCommand.CreateBranch("x")));

        // The repository stays usable in the meantime.
        _box.Write("new", "x");
        await first.Until(s => s.Changes is { Count: 1 }, "changes during the fetch");

        second.Session.Cancel();
        Assert.IsType<GitResult.Cancelled>(await fetch);
        await first.Until(s => s.Running is null, "end");
        Assert.IsType<GitResult.Done>(await second.Session.Run(new GitCommand.CreateBranch("x")));
        await first.Until(s => s.Head!.Branch == "x", "new branch");
    }

    [Fact]
    public async Task Approved_hooks_run_with_commands_and_never_while_reading()
    {
        _box.Init().Commit("a");
        _box.Hook("post-checkout");
        _box.Hook("post-index-change");
        using var view = Open(parts: RepositoryParts.Changes);
        await view.Until(s => s.Changes is not null, "start");
        Assert.IsType<GitResult.AskAboutHooks>(await view.Session.Run(new GitCommand.CreateBranch("x")));

        _approved.Add(_box.Repo);
        Assert.IsType<GitResult.Done>(await view.Session.Run(new GitCommand.CreateBranch("x")));
        Assert.Contains("post-checkout", _box.Marks());
        await view.Until(s => s.Head!.Branch == "x", "branch");
        for (var i = 0; i < 3; i++)
        {
            _box.Write("a", $"{i}");
            view.Session.Refresh();
            await Task.Delay(300);
        }

        Assert.Equal("", _box.Marks());
    }

    [Fact]
    public async Task Nothing_arrives_after_leaving()
    {
        _box.Init().Commit("a");
        var other = _box.Folder("other");
        _box.Init(other).Commit("a", "other", other);
        var view = Open(parts: RepositoryParts.History);
        view.Dispose();
        await Task.Delay(500);
        Assert.Equal(0, view.Count);

        using var next = Open(other, RepositoryParts.History);
        await next.Until(s => Subjects(s) == "other", "other repository");
        Assert.IsNotType<GitResult.Done>(await view.Session.Run(new GitCommand.Fetch()));

        // The actor of the first one has ended and lets go of its folder.
        Directory.Delete(Path.Combine(_box.Repo, @".git\hooks"), recursive: true);
    }

    [Fact]
    public async Task Older_commits_are_added_and_stay_when_new_ones_arrive()
    {
        _box.Init();
        var input = string.Concat(Enumerable.Range(1, 1300).Select(i =>
            $"commit refs/heads/main\ncommitter S <s@example.com> {1700000000 + i} +0000\ndata {$"c{i}".Length}\nc{i}\n"));
        Import(input);
        using var view = Open(parts: RepositoryParts.History);
        var state = await view.Until(s => s.History is not null, "first page");
        Assert.Equal((500, 500, true), (state.History!.Commits.Count, state.History.Rows.Count, state.History.HasMore));
        Assert.Equal("c1300", state.History.Commits[0].Subject);

        view.Session.LoadMore();
        await view.Until(s => s.History!.Commits.Count == 1000, "second page");
        _box.Commit("a", "new");
        state = await view.Until(s => s.History!.Commits[0].Subject == "new", "new commit");
        Assert.Equal(1000, state.History!.Commits.Count);
        view.Session.LoadMore();
        state = await view.Until(s => !s.History!.HasMore, "last page");
        Assert.Equal(1301, state.History!.Commits.Select(c => c.Id).Distinct().Count());
        Assert.Equal("c1", state.History.Commits[^1].Subject);
    }

    private void Import(string input)
    {
        var start = new System.Diagnostics.ProcessStartInfo("git", ["fast-import", "--quiet"])
            { WorkingDirectory = _box.Repo, RedirectStandardInput = true, CreateNoWindow = true };
        using var process = System.Diagnostics.Process.Start(start)!;
        process.StandardInput.Write(input);
        process.StandardInput.Close();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    // What a change on the disk means

    [Theory]
    [InlineData(@"src\a.txt", 2)]
    [InlineData(@".git", 0)]
    [InlineData(@".git\HEAD", 3)]
    [InlineData(@".git\refs\heads\main", 3)]
    [InlineData(@".git\refs\heads\main.lock", 0)]
    [InlineData(@".git\index", 2)]
    [InlineData(@".git\index.lock", 0)]
    [InlineData(@".git\objects\ab\cd", 0)]
    [InlineData(@".git\logs\HEAD", 0)]
    [InlineData(@".git\MERGE_HEAD", 3)]
    [InlineData(@".git\modules\sub\HEAD", 2)]
    [InlineData(@".github\x", 2)]
    public void Changes_on_the_disk_are_classified(string path, int expected)
    {
        var folders = new GitFolders(@"C:\r", @"C:\r\.git", @"C:\r\.git");
        Assert.Equal((RepositoryChange)expected, RepositoryWatcher.Classify(folders, @"C:\r\" + path));
    }

    [Theory]
    [InlineData(@"C:\r\.git\worktrees\t\HEAD", 3)]
    [InlineData(@"C:\r\.git\worktrees\other\HEAD", 0)]
    [InlineData(@"C:\r\.git\refs\heads\x", 3)]
    [InlineData(@"C:\t\a", 2)]
    [InlineData(@"C:\t\.git", 0)]
    public void Changes_of_a_worktree_are_classified(string path, int expected)
    {
        var folders = new GitFolders(@"C:\t", @"C:\r\.git\worktrees\t", @"C:\r\.git");
        Assert.Equal((RepositoryChange)expected, RepositoryWatcher.Classify(folders, path));
    }

    [Fact]
    public async Task Constant_changes_are_reported_and_an_overflow_counts_as_everything()
    {
        var reports = new System.Collections.Concurrent.ConcurrentQueue<RepositoryChange>();
        RepositoryWatcher Watch(string folder) => new(new GitFolders(folder, folder + @"\.git", folder + @"\.git"), reports.Enqueue);
        var limit = TimeSpan.FromSeconds(30);
        var folder = _box.Folder("w");
        var watch = Stopwatch.StartNew();
        using (Watch(folder))
        {
            // Reports have to come while the changes go on.
            for (var i = 0; i < 40 || reports.Count < 2; i++)
            {
                Assert.True(watch.Elapsed < limit, "no reports");
                File.WriteAllText(Path.Combine(folder, "a"), $"{i}");
                await Task.Delay(20);
            }

            // One in 150 ms, however long the changes took.
            var count = reports.Count;
            Assert.InRange(count, 2, (int)(watch.ElapsedMilliseconds / 150) + 2);
            Assert.All(reports, r => Assert.Equal(RepositoryChange.Files, r));
        }

        // In another folder, where no late change can come in between.
        using var watcher = Watch(_box.Folder("quiet"));
        await Task.Delay(200);
        reports.Clear();
        watcher.Add(RepositoryChange.All);
        watch.Restart();
        while (reports.IsEmpty && watch.Elapsed < limit)
            await Task.Delay(10);
        await Task.Delay(300);
        Assert.Equal([RepositoryChange.All], reports);
    }

    [Fact]
    public async Task Command_ends_with_a_message_after_an_unexpected_error()
    {
        _box.Init().Commit("a");
        var fails = true;
        var service = Create("app2", _ => fails ? throw new InvalidOperationException("unexpected") : false);
        var view = new View(null!);
        view.Session = service.Open((FolderLocation)LocationParser.FromPath(_box.Repo), view.Add);
        view.Session.Show(RepositoryParts.None);
        await view.Until(s => s.Head is not null, "state");
        Assert.True(GitAddress.TryParse("https://example.com/a/b.git", out var address));

        var result = await view.Session.Run(new GitCommand.SetOrigin(address)).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal("unexpected", Assert.IsType<GitResult.Failed>(result).Message);
        await view.Until(s => s.Running is null, "the end of the command");

        // The next one works again.
        fails = false;
        Assert.Equal(new GitResult.Done(), await view.Session.Run(new GitCommand.SetOrigin(address)).WaitAsync(TimeSpan.FromSeconds(30)));
        await view.Until(s => s.Origin == address.DisplayText, "origin");
        view.Dispose();
    }
}
