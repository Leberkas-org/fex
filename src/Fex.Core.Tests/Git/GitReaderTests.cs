using Fex.Core.Git;

namespace Fex.Core.Tests.Git;

public sealed class GitReaderTests : IDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly GitSandbox _box = new();

    public void Dispose() => _box.Dispose();

    private async Task<GitHead> Head() => await GitReader.ReadHead(await _box.Open(), None);

    // Finding the repository

    [Fact]
    public async Task Repository_is_found_from_every_kind_of_folder()
    {
        var sub = _box.Folder("sub");
        _box.Init(sub).Commit("s", repo: sub);
        _box.Init().Commit("a");
        _box.Git(_box.Repo, "submodule", "-q", "add", "../sub", @"deep/sub");
        _box.Git(_box.Repo, "worktree", "add", "-q", "../tree");
        var tree = Path.Combine(_box.Path, "tree");
        var git = Path.Combine(_box.Repo, ".git");

        Assert.Equal(new GitFolders(_box.Repo, git, git), GitFolders.Find(_box.Repo));
        Assert.Equal(_box.Repo, GitFolders.Find(_box.Folder(@"repo\x\y"))?.Root);
        Assert.Equal(new GitFolders(tree, Path.Combine(git, @"worktrees\tree"), git), GitFolders.Find(tree));
        var inner = Path.Combine(_box.Repo, @"deep\sub");
        Assert.Equal(new GitFolders(inner, Path.Combine(git, @"modules\deep\sub"), Path.Combine(git, @"modules\deep\sub")), GitFolders.Find(inner));
        foreach (var root in new[] { _box.Repo, tree, inner })
            Assert.True(await GitReader.IsRepository(await _box.Open(root), None));
    }

    [Fact]
    public void Folders_that_are_no_repository()
    {
        Assert.Null(GitFolders.Find(_box.Path));
        Assert.Null(GitFolders.Find(Path.Combine(_box.Path, "missing")));

        _box.Folder(@"empty\.git");
        Assert.Null(GitFolders.Find(Path.Combine(_box.Path, "empty")));

        foreach (var (name, content) in new[] { ("broken", "nonsense"), ("lost", "gitdir: ../nowhere"), ("odd", "gitdir: \0") })
        {
            File.WriteAllText(Path.Combine(_box.Folder(name), ".git"), content);
            Assert.Null(GitFolders.Find(Path.Combine(_box.Path, name)));
        }

        // Looks like a repository without a working folder.
        _box.Git(_box.Folder("bare"), "init", "-q", "--bare");
        Assert.Null(GitFolders.Find(Path.Combine(_box.Path, "bare")));
    }

    [Fact]
    public async Task Damaged_repository_is_refused_with_a_message()
    {
        _box.Init().Commit("a");
        _box.Write(@".git\config", "[broken");

        var error = await Assert.ThrowsAsync<GitException>(async () => await GitReader.IsRepository(await _box.Open(), None));

        Assert.Contains("config", error.Message);
    }

    // Branch

    [Fact]
    public async Task Branch_without_commits_and_without_upstream()
    {
        _box.Init();
        Assert.Equal(new GitHead("main", null), await Head());

        var id = _box.Commit("a");
        Assert.Equal(new GitHead("main", id), await Head());
    }

    [Fact]
    public async Task Ahead_and_behind_and_a_deleted_upstream()
    {
        var other = _box.Folder("other");
        _box.Init(other).Commit("a", repo: other);
        _box.Git(_box.Path, "clone", "-q", "other", "repo");
        _box.Commit("one");
        var id = _box.Commit("two");
        _box.Commit("three", repo: other);
        _box.Git(_box.Repo, "fetch", "-q");

        var expected = new GitHead("main", id, "refs/remotes/origin/main", "origin", "refs/heads/main", false, 2, 1);
        Assert.Equal(expected, await Head());

        _box.Git(_box.Repo, "update-ref", "-d", "refs/remotes/origin/main");
        Assert.Equal(expected with { IsUpstreamGone = true, Ahead = 0, Behind = 0 }, await Head());
    }

    [Fact]
    public async Task Commit_that_is_checked_out_directly()
    {
        var id = _box.Init().Commit("a");
        _box.Git(_box.Repo, "checkout", "-q", "--detach");

        var head = await Head();

        Assert.Equal(new GitHead(null, id), head);
        Assert.Equal(id[..7], head.Name);
    }

    [Fact]
    public async Task References_lead_to_commits()
    {
        var id = _box.Init().Commit("a");
        _box.Git(_box.Repo, "tag", "light");
        _box.Git(_box.Repo, "tag", "-a", "-m", "x", "heavy");
        _box.Git(_box.Repo, "tag", "file", "HEAD:a");
        _box.Git(_box.Repo, "update-ref", "refs/remotes/origin/x/y", id);
        _box.Git(_box.Repo, "symbolic-ref", "refs/remotes/origin/HEAD", "refs/remotes/origin/x/y");

        var references = await GitReader.ReadReferences(await _box.Open(), None);

        Assert.Equal(["main", "origin/x/y", "heavy", "light"], references.Select(r => r.Name));
        Assert.All(references, r => Assert.Equal(id, r.Commit));
    }

    // Unfinished operations

    [Theory]
    [InlineData("merge", GitOperation.Merge)]
    [InlineData("rebase", GitOperation.Rebase)]
    [InlineData("cherry-pick", GitOperation.CherryPick)]
    public void Unfinished_operation_is_recognized(string command, GitOperation expected)
    {
        _box.Init().Commit("a");
        _box.Git(_box.Repo, "switch", "-q", "-c", "other");
        _box.Commit("a");
        _box.Git(_box.Repo, "switch", "-q", "main");
        _box.Commit("a");
        var folders = GitFolders.Find(_box.Repo)!;
        Assert.Equal(GitOperation.None, folders.FindOperation());

        Assert.NotEqual(0, _box.TryGit(_box.Repo, command, "other").ExitCode);

        Assert.Equal(expected, folders.FindOperation());
    }

    // Commits

    [Fact]
    public async Task Commits_of_all_tips_in_pages()
    {
        var first = _box.Init().Commit("a", "first");
        _box.Git(_box.Repo, "switch", "-q", "-c", "other");
        var side = _box.Commit("b", "side");
        _box.Git(_box.Repo, "switch", "-q", "main");
        var main = _box.Commit("c", "main | with \u732b");
        _box.Git(_box.Repo, "merge", "-q", "--no-edit", "other");
        var merge = _box.Git(_box.Repo, "rev-parse", "HEAD");
        _box.Git(_box.Repo, "switch", "-q", "--orphan", "root2");
        var root = _box.Commit("d", "another root");
        _box.Write(".mailmap", "Kim Sample <kim@example.com> Sam Example <sam@example.com>");

        var git = await _box.Open();
        var page = await GitReader.ReadCommits(git, [merge, root], 0, 3, None);
        _box.Commit("e", "added in between");
        var rest = await GitReader.ReadCommits(git, [merge, root], 3, 3, None);

        var all = page.Concat(rest).ToDictionary(c => c.Id);
        Assert.Equal(new[] { first, side, main, merge, root }.Order(), all.Keys.Order());
        Assert.Equal([main, side], all[merge].Parents);
        Assert.Empty(all[root].Parents);
        Assert.Equal("main | with \u732b", all[main].Subject);
        Assert.Equal(("Kim Sample", "kim@example.com"), (all[main].Author, all[main].Email));
        Assert.InRange(all[main].Date, DateTimeOffset.Now.AddMinutes(-2), DateTimeOffset.Now.AddMinutes(1));
    }

    [Fact]
    public async Task Details_of_a_first_a_normal_and_a_merge_commit()
    {
        _box.Init();
        _box.Write("old name.txt", "some text that is long enough to be recognized");
        var first = _box.Commit("a", "first");
        _box.Git(_box.Repo, "switch", "-q", "-c", "other");
        _box.Commit("side file", "side");
        _box.Git(_box.Repo, "switch", "-q", "main");
        _box.Git(_box.Repo, "mv", "old name.txt", "new name.txt");
        File.Delete(Path.Combine(_box.Repo, "a"));
        var second = _box.Commit("dir/b", "subject\n\nbody\n\n# not a comment");
        _box.Git(_box.Repo, "merge", "-q", "--no-edit", "other");
        var git = await _box.Open();

        var details = await GitReader.ReadDetails(git, first, None);
        Assert.Equal([new("a", GitChangeKind.New), new("old name.txt", GitChangeKind.New)], details.Changes);

        details = await GitReader.ReadDetails(git, second, None);
        Assert.Equal("subject\n\nbody", details.Message[..13]);
        Assert.Equal(
            [new("a", GitChangeKind.Deleted), new("dir/b", GitChangeKind.New), new("new name.txt", GitChangeKind.Renamed, "old name.txt")],
            details.Changes);

        details = await GitReader.ReadDetails(git, _box.Git(_box.Repo, "rev-parse", "HEAD"), None);
        Assert.Equal([new("side file", GitChangeKind.New)], details.Changes);
        await Assert.ThrowsAsync<GitException>(() => GitReader.ReadDetails(git, "--output=x", None));
    }

    // Changes

    [Fact]
    public async Task Every_kind_of_change_is_listed_once()
    {
        _box.Init();
        foreach (var name in new[] { "changed", "deleted", "deleted staged", "renamed with a long content", "forgotten", "changed twice", "same" })
            _box.Write(name, name);
        _box.Commit("a");
        _box.Write("changed", "x");
        File.Delete(Path.Combine(_box.Repo, "deleted"));
        _box.Git(_box.Repo, "rm", "-q", "deleted staged");
        _box.Git(_box.Repo, "mv", "renamed with a long content", "sub name");
        _box.Git(_box.Repo, "rm", "-q", "--cached", "forgotten");
        _box.Write("changed twice", "x");
        _box.Write("new staged", "x");
        _box.Git(_box.Repo, "add", "changed twice", "new staged");
        _box.Write("changed twice", "y");
        _box.Write("dir/new \u732b\u00fc", "x");
        _box.Write(".gitignore", "ignored\n");
        _box.Write("ignored", "x");
        _box.Init(_box.Folder(@"repo\inner"));

        var changes = await GitReader.ReadChanges(await _box.Open(), None);

        Assert.Equal(
            [
                new(".gitignore", GitChangeKind.New, IsUntracked: true),
                new("changed", GitChangeKind.Changed),
                new("changed twice", GitChangeKind.Changed),
                new("deleted", GitChangeKind.Deleted),
                new("deleted staged", GitChangeKind.Deleted),
                new("dir/new \u732b\u00fc", GitChangeKind.New, IsUntracked: true),
                new("forgotten", GitChangeKind.Changed, IsUntracked: true),
                new("new staged", GitChangeKind.New),
                new("sub name", GitChangeKind.Renamed, "renamed with a long content"),
            ],
            changes);
    }

    [Fact]
    public async Task Conflicts_are_listed()
    {
        _box.Init().Commit("a");
        _box.Git(_box.Repo, "switch", "-q", "-c", "other");
        _box.Commit("a");
        _box.Git(_box.Repo, "switch", "-q", "main");
        _box.Commit("a");
        _box.TryGit(_box.Repo, "merge", "other");

        Assert.Equal([new GitChange("a", GitChangeKind.Conflict)], await GitReader.ReadChanges(await _box.Open(), None));
    }

    // Side effects

    [Fact]
    public async Task Reading_neither_disturbs_other_programs_nor_runs_hooks()
    {
        _box.Init().Commit("a");
        foreach (var hook in new[] { "post-index-change", "reference-transaction" })
            _box.Hook(hook);
        _box.Write("a", "touched");
        _box.Marks();
        var git = await _box.Open();
        using var end = new CancellationTokenSource();
        var reads = 0;
        var reading = Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(async () =>
        {
            while (!end.IsCancellationRequested)
            {
                await GitReader.ReadChanges(git, None);
                await GitReader.ReadHead(git, None);
                Interlocked.Increment(ref reads);
            }
        })));

        await Task.Delay(1000);
        Assert.Equal("", _box.Marks());
        for (var i = 0; i < 15; i++)
            _box.Commit("b" + i);
        end.Cancel();
        await reading;

        Assert.True(reads > 5, $"only {reads} reads");
        Assert.Equal("16", _box.Git(_box.Repo, "rev-list", "--count", "HEAD"));
    }
}
