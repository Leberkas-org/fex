using Fex.Core.Git;

namespace Fex.Core.Tests.Git;

/// <summary>
/// Pushes from one temporary folder to another. Runs only if whoever starts the tests allows it by setting the variable
/// FEX_PUSH_TESTS to 1.
/// </summary>
public sealed class GitPushTests : IDisposable, ICommandMonitor
{
    private const string Reason = "Pushes between temporary folders. Set FEX_PUSH_TESTS=1 to allow it.";

    private readonly GitSandbox _box = new();
    private readonly string _server;

    public GitPushTests()
    {
        _server = _box.Folder("server.git");
        _box.Git(_server, "init", "-q", "--bare");
        _box.Init().Commit("a");
    }

    public static bool IsAllowed => Environment.GetEnvironmentVariable("FEX_PUSH_TESTS") == "1";

    public void Dispose() => _box.Dispose();

    void ICommandMonitor.Report(string text) { }

    void ICommandMonitor.BeginChanges() { }

    private Task<GitResult> Push(string? remote = null, HookAnswer answer = HookAnswer.None) =>
        new GitCommands(_box.Runner, GitFolders.Find(_box.Repo)!, answer, false, this, CancellationToken.None)
            .Run(new GitCommand.Push(remote));

    private void AddOrigin() => _box.Git(_box.Repo, "remote", "add", "origin", _server);

    private string Main(string repo) => _box.Git(repo, "rev-parse", "refs/heads/main");

    /// <summary>Someone else adds a commit on the server.</summary>
    private string CommitOnServer()
    {
        var parent = Main(_server);
        var tree = _box.Git(_server, "rev-parse", "main^{tree}");
        var id = _box.Git(_server, "commit-tree", tree, "-p", parent, "-m", "theirs");
        _box.Git(_server, "update-ref", "refs/heads/main", id);
        return id;
    }

    [Fact(Skip = Reason, SkipUnless = nameof(IsAllowed))]
    public async Task New_branch_is_created_and_followed()
    {
        AddOrigin();

        Assert.IsType<GitResult.Done>(await Push());

        Assert.Equal(Main(_box.Repo), Main(_server));
        var head = await GitReader.ReadHead(await _box.Open(), CancellationToken.None);
        Assert.Equal("refs/remotes/origin/main", head.Upstream);
        _box.Commit("b");
        Assert.IsType<GitResult.Done>(await Push());
        Assert.Equal(Main(_box.Repo), Main(_server));
    }

    [Fact(Skip = Reason, SkipUnless = nameof(IsAllowed))]
    public async Task User_chooses_between_several_remotes()
    {
        var other = _box.Folder("other.git");
        _box.Git(other, "init", "-q", "--bare");
        AddOrigin();
        _box.Git(_box.Repo, "remote", "add", "other", other);

        Assert.Equal(["origin", "other"], Assert.IsType<GitResult.AskForRemote>(await Push()).Remotes);
        Assert.IsType<GitResult.Done>(await Push("other"));

        Assert.Equal(Main(_box.Repo), Main(other));
        Assert.Equal("", _box.Git(_server, "for-each-ref"));
    }

    [Theory(Skip = Reason, SkipUnless = nameof(IsAllowed))]
    [InlineData(null, null)]
    [InlineData("remote.origin.push", "+refs/heads/main:refs/heads/main")]
    [InlineData("remote.origin.mirror", "true")]
    [InlineData("push.default", "matching")]
    public async Task Commits_on_the_server_are_never_overwritten(string? key, string? value)
    {
        AddOrigin();
        Assert.IsType<GitResult.Done>(await Push());
        var theirs = CommitOnServer();
        _box.Commit("b");
        if (key is not null)
            _box.Git(_box.Repo, "config", key, value!);

        var message = Assert.IsType<GitResult.Failed>(await Push()).Message;

        Assert.StartsWith("The branch on the server has commits", message);
        Assert.Equal(theirs, Main(_server));
    }

    [Fact(Skip = Reason, SkipUnless = nameof(IsAllowed))]
    public async Task Mirror_deletes_no_other_branches()
    {
        AddOrigin();
        Assert.IsType<GitResult.Done>(await Push());
        _box.Git(_server, "branch", "theirs", "main");
        _box.Git(_box.Repo, "config", "remote.origin.mirror", "true");
        _box.Commit("b");

        Assert.IsType<GitResult.Done>(await Push());

        Assert.Equal("main\ntheirs", _box.Git(_server, "branch", "--format=%(refname:short)"));
    }

    [Fact(Skip = Reason, SkipUnless = nameof(IsAllowed))]
    public async Task Hooks_on_both_sides_need_approval()
    {
        AddOrigin();
        _box.Hook("pre-push");
        _box.Hook("post-receive", Path.Combine(_server, "hooks"));

        Assert.Equal(["pre-push", "post-receive"], Assert.IsType<GitResult.AskAboutHooks>(await Push()).Hooks.Names);
        Assert.IsType<GitResult.Done>(await Push(answer: HookAnswer.Skip));
        Assert.Equal("", _box.Marks());

        _box.Commit("b");
        _box.Marks();
        Assert.IsType<GitResult.Done>(await Push(answer: HookAnswer.Run));
        Assert.Equal("post-receive pre-push", _box.Marks());
    }
}
