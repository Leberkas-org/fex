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

    public static bool IsAllowed => GitSandbox.IsPushAllowed;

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

    // Tags

    private Task<GitResult> Tag(
        string name, string? target = null, HookAnswer answer = HookAnswer.None, UnpushedCommit unpushed = UnpushedCommit.Refuse,
        CancellationToken cancellation = default) =>
        new GitCommands(_box.Runner, GitFolders.Find(_box.Repo)!, answer, false, this, cancellation)
            .Run(new GitCommand.CreateTag(name, target ?? Main(_box.Repo), "origin", unpushed));

    private async Task<string> TagFails(string name, string? target = null, CancellationToken cancellation = default) =>
        Assert.IsType<GitResult.Failed>(await Tag(name, target, cancellation: cancellation)).Message;

    private string Tags(string repo) => _box.Git(repo, "for-each-ref", "--format=%(refname:strip=2) %(objectname)", "refs/tags");

    [Fact(Skip = Reason, SkipUnless = nameof(IsAllowed))]
    public async Task Only_the_new_tag_is_pushed()
    {
        AddOrigin();
        Assert.IsType<GitResult.Done>(await Push());
        _box.Git(_box.Repo, "tag", "-a", "-m", "x", "other");
        _box.Git(_box.Repo, "config", "push.followTags", "true");

        Assert.IsType<GitResult.Done>(await Tag("v0.1.0"));

        Assert.Equal($"v0.1.0 {Main(_box.Repo)}", Tags(_server));
        Assert.Contains("already on 'origin'", await TagFails("v0.1.0"));
        Assert.Equal($"v0.1.0 {Main(_box.Repo)}", Tags(_server));
    }

    [Fact(Skip = Reason, SkipUnless = nameof(IsAllowed))]
    public async Task Tag_of_an_unpushed_commit_leaves_the_branch()
    {
        AddOrigin();
        Assert.IsType<GitResult.Done>(await Push());
        var before = Main(_server);
        var id = _box.Commit("b");

        Assert.IsType<GitResult.Done>(await Tag("x", unpushed: UnpushedCommit.Push));

        Assert.Equal((before, $"x {id}"), (Main(_server), Tags(_server)));
    }

    [Fact(Skip = Reason, SkipUnless = nameof(IsAllowed))]
    public async Task Failed_push_of_a_tag_can_be_repeated()
    {
        AddOrigin();
        Assert.IsType<GitResult.Done>(await Push());
        _box.Git(_box.Repo, "remote", "set-url", "origin", Path.Combine(_box.Path, "missing"));

        var message = await TagFails("v0.1.0");

        Assert.Contains("create 'v0.1.0' again", message);
        Assert.Contains("missing", message);
        Assert.Equal($"v0.1.0 {Main(_box.Repo)}", Tags(_box.Repo));
        _box.Git(_box.Repo, "remote", "set-url", "origin", _server);
        Assert.IsType<GitResult.Done>(await Tag("v0.1.0"));
        Assert.Equal(Tags(_box.Repo), Tags(_server));
    }

    [Theory(Skip = Reason, SkipUnless = nameof(IsAllowed))]
    [InlineData(null, null)]
    [InlineData("remote.origin.push", "+refs/tags/*:refs/tags/*")]
    [InlineData("remote.origin.mirror", "true")]
    public async Task Tags_on_the_server_are_never_overwritten(string? key, string? value)
    {
        AddOrigin();
        Assert.IsType<GitResult.Done>(await Push());
        _box.Git(_server, "tag", "v0.1.0", "main");
        var theirs = Tags(_server);
        _box.Commit("b");
        Assert.IsType<GitResult.Done>(await Push());
        if (key is not null)
            _box.Git(_box.Repo, "config", key, value!);

        Assert.Contains("already another tag named 'v0.1.0' on 'origin'", await TagFails("v0.1.0"));
        Assert.Equal((theirs, ""), (Tags(_server), Tags(_box.Repo)));

        // A tag that was here before stays.
        _box.Git(_box.Repo, "tag", "v0.1.0");
        Assert.Contains("still here", await TagFails("v0.1.0"));
        Assert.Equal((theirs, $"v0.1.0 {Main(_box.Repo)}"), (Tags(_server), Tags(_box.Repo)));
    }

    [Fact(Skip = Reason, SkipUnless = nameof(IsAllowed))]
    public async Task Hooks_on_both_sides_of_a_tag_need_approval()
    {
        AddOrigin();
        Assert.IsType<GitResult.Done>(await Push());
        _box.Hook("pre-push");
        _box.Hook("post-receive", Path.Combine(_server, "hooks"));

        Assert.Equal(["pre-push", "post-receive"], Assert.IsType<GitResult.AskAboutHooks>(await Tag("x")).Hooks.Names);
        Assert.Equal("", Tags(_box.Repo));
        Assert.IsType<GitResult.Done>(await Tag("x", answer: HookAnswer.Skip));
        Assert.Equal("", _box.Marks());
        Assert.IsType<GitResult.Done>(await Tag("y", answer: HookAnswer.Run));
        Assert.Equal("post-receive pre-push", _box.Marks());
    }

    [Fact(Skip = Reason, SkipUnless = nameof(IsAllowed))]
    public async Task Cancelled_push_of_a_tag_can_be_repeated()
    {
        AddOrigin();
        Assert.IsType<GitResult.Done>(await Push());

        // A connection that never answers.
        using var silent = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        silent.Start();
        _box.Git(_box.Repo, "remote", "set-url", "origin", $"http://localhost:{((System.Net.IPEndPoint)silent.LocalEndpoint).Port}/x");
        using var cancellation = new CancellationTokenSource();
        var tag = TagFails("x", cancellation: cancellation.Token);
        using var client = await silent.AcceptTcpClientAsync();
        cancellation.Cancel();

        Assert.Contains("cancelled", await tag);
        Assert.Equal($"x {Main(_box.Repo)}", Tags(_box.Repo));
        _box.Git(_box.Repo, "remote", "set-url", "origin", _server);
        Assert.IsType<GitResult.Done>(await Tag("x"));
    }
}
