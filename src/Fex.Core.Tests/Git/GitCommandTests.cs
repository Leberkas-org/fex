using Fex.Core.Git;

namespace Fex.Core.Tests.Git;

/// <summary>Commands of the user, with other repositories in the same temporary folder as servers.</summary>
public sealed class GitCommandTests : IDisposable, ICommandMonitor
{
    private readonly GitSandbox _box = new();
    private readonly List<string> _reports = [];

    public void Dispose() => _box.Dispose();

    void ICommandMonitor.Report(string text) => _reports.Add(text);

    void ICommandMonitor.BeginChanges() { }

    private Task<GitResult> Run(GitCommand command, HookAnswer answer = HookAnswer.None, bool isApproved = false) =>
        new GitCommands(_box.Runner, GitFolders.Find(_box.Repo)!, answer, isApproved, this, CancellationToken.None).Run(command);

    private async Task Do(GitCommand command) => Assert.Equal(new GitResult.Done(), await Run(command));

    private async Task<string> Fails(GitCommand command) => Assert.IsType<GitResult.Failed>(await Run(command)).Message;

    private string Head(string? repo = null) => _box.Git(repo ?? _box.Repo, "rev-parse", "HEAD");

    private string Status() => _box.Git(_box.Repo, "status", "--porcelain").Replace("\n", " | ", StringComparison.Ordinal);

    private async Task<IReadOnlyList<GitChange>> Changes(params string[] paths) =>
        [.. (await GitReader.ReadChanges(await _box.Open(), CancellationToken.None)).Where(c => paths.Length == 0 || paths.Contains(c.Path))];

    /// <summary>A server with one commit and a clone of it.</summary>
    private string Cloned()
    {
        var server = _box.Folder("server");
        _box.Init(server).Commit("a", repo: server);
        _box.Git(_box.Path, "clone", "-q", "server", "repo");
        return server;
    }

    // Fetch

    [Fact]
    public async Task Fetch_updates_only_remote_branches()
    {
        var server = Cloned();
        var before = Head();
        var latest = _box.Commit("b", repo: server);

        await Do(new GitCommand.Fetch());

        Assert.Equal(before, Head());
        Assert.Equal(latest, _box.Git(_box.Repo, "rev-parse", "origin/main"));
        Assert.Equal(1, (await GitReader.ReadHead(await _box.Open(), CancellationToken.None)).Behind);
    }

    [Fact]
    public async Task Fetch_does_not_replace_local_branches_even_if_the_settings_say_so()
    {
        var server = Cloned();
        _box.Git(_box.Repo, "branch", "other");
        _box.Git(server, "branch", "other");
        _box.Git(server, "switch", "-q", "other");
        var theirs = _box.Commit("b", repo: server);
        _box.Git(_box.Repo, "config", "remote.origin.fetch", "+refs/heads/*:refs/heads/*");

        await Do(new GitCommand.Fetch());

        Assert.Equal(Head(), _box.Git(_box.Repo, "rev-parse", "other"));
        Assert.Equal(theirs, _box.Git(_box.Repo, "rev-parse", "origin/other"));
    }

    [Fact]
    public async Task Fetch_without_a_remote_explains_itself()
    {
        _box.Init().Commit("a");
        Assert.Contains("no remote", await Fails(new GitCommand.Fetch()));
    }

    // Pull

    [Fact]
    public async Task Pull_moves_the_branch_forward()
    {
        var server = Cloned();
        var latest = _box.Commit("b", repo: server);

        await Do(new GitCommand.Pull());

        Assert.Equal(latest, Head());
        Assert.True(File.Exists(Path.Combine(_box.Repo, "b")));
        await Do(new GitCommand.Pull());
    }

    [Theory]
    [InlineData("false", 2)]
    [InlineData("true", 1)]
    public async Task Pull_follows_the_users_settings(string rebase, int parents)
    {
        var server = Cloned();
        _box.Commit("b", repo: server);
        _box.Commit("c");
        _box.Git(_box.Repo, "config", "--global", "pull.rebase", rebase);

        await Do(new GitCommand.Pull());

        Assert.Equal(parents, _box.Git(_box.Repo, "log", "-1", "--format=%P").Split(' ').Length);
        Assert.True(File.Exists(Path.Combine(_box.Repo, "b")) && File.Exists(Path.Combine(_box.Repo, "c")));
    }

    [Fact]
    public async Task Pull_without_a_configured_method_changes_nothing()
    {
        var server = Cloned();
        _box.Commit("b", repo: server);
        var own = _box.Commit("c");

        Assert.Contains("divergent", await Fails(new GitCommand.Pull()));

        Assert.Equal(own, Head());
        Assert.Equal("", Status());
    }

    [Theory]
    [InlineData("false")]
    [InlineData("true")]
    public async Task Conflicts_can_be_aborted(string rebase)
    {
        var server = Cloned();
        _box.Commit("a", repo: server);
        var own = _box.Commit("a");
        _box.Git(_box.Repo, "config", "--global", "pull.rebase", rebase);

        Assert.IsType<GitResult.Stopped>(await Run(new GitCommand.Pull()));

        Assert.Equal([new GitChange("a", GitChangeKind.Conflict)], await Changes());
        foreach (var command in new GitCommand[] { new GitCommand.Pull(), new GitCommand.CreateBranch("x"), new GitCommand.CreateTag("x", own), new GitCommand.Switch("refs/heads/main") })
            Assert.Contains("unfinished", await Fails(command));

        await Do(new GitCommand.Abort());

        Assert.Equal(own, Head());
        Assert.Equal("main", _box.Git(_box.Repo, "branch", "--show-current"));
        Assert.Equal("", Status());
        Assert.Contains("nothing to abort", await Fails(new GitCommand.Abort()));
    }

    // Branches

    [Fact]
    public async Task Switch_to_local_and_remote_branches()
    {
        var server = Cloned();
        _box.Git(server, "branch", "feature/one");
        _box.Git(_box.Repo, "branch", "local");
        await Do(new GitCommand.Fetch());

        await Do(new GitCommand.Switch("refs/heads/local"));
        Assert.Equal("local", _box.Git(_box.Repo, "branch", "--show-current"));

        await Do(new GitCommand.Switch("refs/remotes/origin/feature/one"));
        var head = await GitReader.ReadHead(await _box.Open(), CancellationToken.None);
        Assert.Equal(("feature/one", "refs/remotes/origin/feature/one"), (head.Branch, head.Upstream));

        // The local counterpart exists by now.
        await Do(new GitCommand.Switch("refs/heads/main"));
        await Do(new GitCommand.Switch("refs/remotes/origin/feature/one"));
        Assert.Equal("feature/one", _box.Git(_box.Repo, "branch", "--show-current"));
    }

    [Fact]
    public async Task Switch_never_overwrites_changes()
    {
        _box.Init().Commit("a");
        _box.Git(_box.Repo, "switch", "-q", "-c", "other");
        _box.Commit("a");
        _box.Git(_box.Repo, "switch", "-q", "main");
        _box.Write("a", "mine");

        Assert.Contains("a", await Fails(new GitCommand.Switch("refs/heads/other")));

        Assert.Equal("main", _box.Git(_box.Repo, "branch", "--show-current"));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(_box.Repo, "a")));
    }

    [Theory]
    [InlineData("with space", "cannot be the name")]
    [InlineData("-x", "cannot be the name")]
    [InlineData("a..b", "cannot be the name")]
    [InlineData("@{-1}", "cannot be the name")]
    [InlineData("", "cannot be the name")]
    [InlineData("MAIN", "already a branch named 'main'")]
    public async Task Branch_names_are_checked(string name, string reason)
    {
        _box.Init().Commit("a");
        _box.Git(_box.Repo, "switch", "-q", "-c", "other");

        Assert.Contains(reason, await Fails(new GitCommand.CreateBranch(name)));

        Assert.Equal("main\nother", _box.Git(_box.Repo, "branch", "--format=%(refname:short)"));
    }

    [Fact]
    public async Task New_branch_starts_here()
    {
        var id = _box.Init().Commit("a");
        _box.Write("a", "changed");

        await Do(new GitCommand.CreateBranch(" feature/x "));

        Assert.Equal("feature/x", _box.Git(_box.Repo, "branch", "--show-current"));
        Assert.Equal(id, Head());
        Assert.Equal("changed", File.ReadAllText(Path.Combine(_box.Repo, "a")));
    }

    // Tags. GitPushTests has those that are pushed.

    private string Tags(string? repo = null) =>
        _box.Git(repo ?? _box.Repo, "for-each-ref", "--format=%(refname:strip=2) %(objecttype) %(objectname)", "refs/tags");

    [Fact]
    public async Task Tag_is_created_at_any_commit()
    {
        var first = _box.Init().Commit("a");
        var second = _box.Commit("b");
        _box.Write("a", "changed");

        // Git would ask for a message to sign.
        _box.Git(_box.Repo, "config", "tag.gpgSign", "true");
        await Do(new GitCommand.CreateTag(" v0.1.0 ", second));
        await Do(new GitCommand.CreateTag("some/older", first));

        Assert.Equal($"some/older commit {first}\nv0.1.0 commit {second}", Tags());
        Assert.Equal((second, "main", "M a"), (Head(), _box.Git(_box.Repo, "branch", "--show-current"), Status().Trim()));
    }

    [Theory]
    [InlineData("with space", "cannot be the name")]
    [InlineData("-d", "cannot be the name")]
    [InlineData("a..b", "cannot be the name")]
    [InlineData("/a", "cannot be the name")]
    [InlineData("", "cannot be the name")]
    [InlineData("taken", "already a tag named 'taken'")]
    [InlineData("TAKEN", "already a tag named 'taken'")]
    [InlineData("file", "already a tag named 'file'")]
    public async Task Tag_names_are_checked(string name, string reason)
    {
        var id = _box.Init().Commit("a");
        _box.Git(_box.Repo, "tag", "taken");
        _box.Git(_box.Repo, "tag", "file", "HEAD:a");
        var before = Tags();

        Assert.Contains(reason, await Fails(new GitCommand.CreateTag(name, id)));

        Assert.Equal(before, Tags());
    }

    [Fact]
    public async Task Existing_tag_stays_at_its_commit()
    {
        _box.Init().Commit("a");
        _box.Git(_box.Repo, "tag", "v1");
        _box.Git(_box.Repo, "remote", "add", "origin", "https://example.invalid/x.git");
        var before = Tags();

        Assert.Contains("already a tag", await Fails(new GitCommand.CreateTag("v1", _box.Commit("b"), "origin", UnpushedCommit.Push)));

        Assert.Equal(before, Tags());
    }

    [Fact]
    public async Task Hooks_of_a_tag_need_approval()
    {
        var id = _box.Init().Commit("a");
        _box.Hook("reference-transaction");

        Assert.Equal(["reference-transaction"], Assert.IsType<GitResult.AskAboutHooks>(await Run(new GitCommand.CreateTag("x", id))).Hooks.Names);
        Assert.Equal("", Tags());
        Assert.IsType<GitResult.Done>(await Run(new GitCommand.CreateTag("x", id), HookAnswer.Skip));
        Assert.Equal("", _box.Marks());
        Assert.IsType<GitResult.Done>(await Run(new GitCommand.CreateTag("y", id), HookAnswer.Run));
        Assert.Equal("reference-transaction", _box.Marks());
    }

    /// <summary>All of this ends before anything is pushed.</summary>
    [Fact]
    public async Task Commit_of_a_pushed_tag_should_be_on_the_server()
    {
        Cloned();
        var id = _box.Commit("b");

        Assert.IsType<GitResult.AskAboutUnpushed>(await Run(new GitCommand.CreateTag("x", id, "origin")));
        Assert.Contains("Push the branch first", await Fails(new GitCommand.CreateTag("x", id, "origin", UnpushedCommit.Refuse)));
        Assert.Contains("no longer exists", await Fails(new GitCommand.CreateTag("x", id, "other")));

        // The next question shows that the first one is answered, or not asked for a commit that is there.
        _box.Hook("pre-push");
        Assert.IsType<GitResult.AskAboutHooks>(await Run(new GitCommand.CreateTag("x", id, "origin", UnpushedCommit.Push)));
        var known = _box.Git(_box.Repo, "rev-parse", "origin/main");
        Assert.IsType<GitResult.AskAboutHooks>(await Run(new GitCommand.CreateTag("x", known, "origin", UnpushedCommit.Refuse)));
        Assert.Equal("", Tags());
    }

    // Commit

    [Fact]
    public async Task Commit_contains_exactly_the_ticked_files()
    {
        _box.Init();
        foreach (var name in new[] { "changed", "deleted", "renamed with a long content", "staged elsewhere", "not ticked" })
            _box.Write(name, name);
        _box.Commit("a");
        _box.Write("changed", "x");
        _box.Write("not ticked", "x");
        _box.Write("staged elsewhere", "x");
        _box.Write("dir/new \u732b", "x");
        _box.Write("new, not ticked", "x");
        File.Delete(Path.Combine(_box.Repo, "deleted"));
        _box.Git(_box.Repo, "mv", "renamed with a long content", "new name");
        _box.Git(_box.Repo, "add", "staged elsewhere");

        var ticked = await Changes("changed", "deleted", "new name", "dir/new \u732b");
        Assert.Equal(4, ticked.Count);
        await Do(new GitCommand.Commit(ticked, "# 1 subject \u732b\n\n# body\n"));

        var details = await GitReader.ReadDetails(await _box.Open(), Head(), CancellationToken.None);
        Assert.Equal(ticked.Select(t => t with { IsUntracked = false }), details.Changes);
        Assert.Equal("# 1 subject \u732b\n\n# body", details.Message);
        Assert.Equal("M  \"staged elsewhere\" |  M \"not ticked\" | ?? \"new, not ticked\"",
            string.Join(" | ", Status().Split(" | ").OrderByDescending(l => l[0] == 'M').ThenBy(l => l[0] == '?')));
        Assert.Empty(Directory.GetFiles(_box.Runner.Folder, "message-*"));
    }

    [Fact]
    public async Task Refused_commit_leaves_everything_as_it_was()
    {
        _box.Init().Commit("a");
        _box.Write("a", "x");
        _box.Write("staged", "x");
        _box.Git(_box.Repo, "add", "staged");
        _box.Write("new", "x");
        _box.Hook("pre-commit", then: "echo not today >&2; exit 1");
        var (before, status) = (Head(), Status());

        var result = await Run(new GitCommand.Commit(await Changes(), "x"), HookAnswer.Run);

        Assert.Contains("not today", Assert.IsType<GitResult.Failed>(result).Message);
        Assert.Equal((before, status), (Head(), Status()));
    }

    [Fact]
    public async Task First_commit_of_a_repository()
    {
        _box.Init();
        _box.Write("a", "x");
        _box.Write("b", "x");

        await Do(new GitCommand.Commit(await Changes("a"), "first"));

        Assert.Equal("?? b", Status());
    }

    [Fact]
    public async Task Files_that_need_a_filter_of_the_repository_are_refused()
    {
        _box.Init().Commit("a");
        _box.Git(_box.Repo, "switch", "-q", "-c", "other");
        _box.Write(".gitattributes", "*.f filter=secret\n");
        _box.Write("x.f", "plain");
        _box.Commit("a");
        _box.Git(_box.Repo, "config", "filter.secret.clean", _box.Marker("clean"));
        _box.Git(_box.Repo, "config", "filter.secret.required", "true");
        _box.Write("x.f", "changed");
        _box.Write("b", "x");
        var before = Head();

        Assert.Contains("filter.secret", await Fails(new GitCommand.Commit(await Changes(), "x")));
        Assert.Contains("filter.secret", await Fails(new GitCommand.Switch("refs/heads/other")));
        Assert.Equal(before, Head());

        // Other files are not affected.
        await Do(new GitCommand.Commit(await Changes("b"), "x"));
        Assert.Equal("", _box.Marks());
    }

    // Hooks

    public static TheoryData<string, string> Triggered => new()
    {
        { "fetch", "reference-transaction" },
        { "pull", "post-checkout post-commit post-merge pre-commit pre-merge-commit pre-rebase reference-transaction" },
        { "push", "pre-push reference-transaction" },
        { "switch", "post-checkout reference-transaction" },
        { "create", "post-checkout reference-transaction" },
        { "tag", "reference-transaction" },
        { "tag and push", "pre-push reference-transaction" },
        { "commit", "post-commit pre-commit reference-transaction" },
        { "abort", "post-checkout post-merge reference-transaction" },
    };

    [Theory]
    [MemberData(nameof(Triggered))]
    public async Task Hooks_a_command_would_run_are_found(string command, string expected)
    {
        _box.Init().Commit("a");
        foreach (var hook in new[] { "pre-commit", "post-commit", "post-merge", "pre-merge-commit", "post-checkout", "pre-rebase", "pre-push", "reference-transaction", "update" })
            _box.Hook(hook);
        _box.Hook("commit-msg.sample");
        GitCommand which = command switch
        {
            "fetch" => new GitCommand.Fetch(),
            "pull" => new GitCommand.Pull(),
            "push" => new GitCommand.Push(),
            "switch" => new GitCommand.Switch("refs/heads/x"),
            "create" => new GitCommand.CreateBranch("x"),
            "tag" => new GitCommand.CreateTag("x", ""),
            "tag and push" => new GitCommand.CreateTag("x", "", "origin"),
            "commit" => new GitCommand.Commit([], ""),
            _ => new GitCommand.Abort(),
        };

        var hooks = GitHooks.Find(await _box.Open(), Path.Combine(_box.Repo, ".git"), GitHooks.TriggeredBy(which));

        Assert.Equal(expected, string.Join(' ', hooks!.Names.Order()));
    }

    [Fact]
    public async Task User_decides_about_hooks()
    {
        _box.Init().Commit("a");
        _box.Hook("pre-commit");
        _box.Hook("post-checkout");
        async Task<GitResult> Commit(HookAnswer answer, bool isApproved = false)
        {
            _box.Write("a", Guid.NewGuid().ToString());
            return await Run(new GitCommand.Commit(await Changes(), "x"), answer, isApproved);
        }

        var before = Head();
        var question = Assert.IsType<GitResult.AskAboutHooks>(await Commit(HookAnswer.None)).Hooks;
        Assert.Equal(["pre-commit"], question.Names);
        Assert.Equal(Path.Combine(_box.Repo, @".git\hooks"), question.Folder);
        Assert.Equal(before, Head());

        Assert.IsType<GitResult.Done>(await Commit(HookAnswer.Skip));
        Assert.Equal("", _box.Marks());
        Assert.IsType<GitResult.Done>(await Commit(HookAnswer.Run));
        Assert.Equal("pre-commit", _box.Marks());
        Assert.IsType<GitResult.Done>(await Commit(HookAnswer.None, isApproved: true));
        Assert.Equal("pre-commit", _box.Marks());
    }

    [Theory]
    [InlineData(".husky", true)]
    [InlineData("OUTSIDE", true)]
    public async Task Hooks_folder_in_the_repositorys_settings_needs_approval(string folder, bool asks)
    {
        _box.Init().Commit("a");
        folder = folder.Replace("OUTSIDE", _box.Folder("outside").Replace('\\', '/'), StringComparison.Ordinal);
        _box.Hook("pre-commit", Path.GetFullPath(folder, _box.Repo));
        _box.Git(_box.Repo, "config", "core.hooksPath", folder);
        _box.Write("a", "x");

        var result = await Run(new GitCommand.Commit(await Changes(), "x"));

        Assert.Equal(asks, result is GitResult.AskAboutHooks);
        Assert.Equal("", _box.Marks());
    }

    [Theory]
    [InlineData("~/own-hooks", "own-hooks", false)]
    [InlineData(".githooks", @"repo\.githooks", true)]
    public async Task Hooks_folder_of_the_user_needs_approval_only_inside_the_repository(string setting, string folder, bool asks)
    {
        _box.Init().Commit("a");
        _box.Hook("pre-commit", Path.Combine(_box.Path, folder));
        _box.Git(_box.Repo, "config", "--global", "core.hooksPath", setting);
        _box.Hook("commit-msg");
        _box.Write("a", "x");
        var change = await Changes("a");

        var result = await Run(new GitCommand.Commit(change, "x"));

        Assert.Equal(asks, result is GitResult.AskAboutHooks);
        Assert.Equal(asks ? "" : "pre-commit", _box.Marks());
    }

    // Origin

    [Fact]
    public async Task Origin_is_added_or_replaced()
    {
        _box.Init();
        Assert.True(GitAddress.TryParse("git@github.com:Leberkas-org/fex.git", out var first));
        Assert.True(GitAddress.TryParse("https://github.com/Leberkas-org/fex.git", out var second));

        await Do(new GitCommand.SetOrigin(first));
        Assert.Equal(first.Text, _box.Git(_box.Repo, "remote", "get-url", "origin"));
        await Do(new GitCommand.SetOrigin(second));
        Assert.Equal(second.Text, _box.Git(_box.Repo, "remote", "get-url", "origin"));
        Assert.Equal("+refs/heads/*:refs/remotes/origin/*", _box.Git(_box.Repo, "config", "remote.origin.fetch"));
    }

    [Theory]
    [InlineData("git@github.com:Leberkas-org/fex.git", "fex")]
    [InlineData("  https://github.com/Leberkas-org/fex.git\r\n", "fex")]
    [InlineData("ssh://git@example.com:2222/team/some.tool.git", "some.tool")]
    [InlineData("git@ssh.dev.azure.com:v3/org/project/repo", "repo")]
    [InlineData("https://github.com/Leberkas-org/fex", null)]
    [InlineData("https://example.com/", null)]
    [InlineData("https://example.com/a b.git", null)]
    [InlineData("https://example.com/a.git\nhttps://example.com/b.git", null)]
    [InlineData("ext::sh -c x.git", null)]
    [InlineData("file:///c:/x.git", null)]
    [InlineData(@"C:\x.git", null)]
    [InlineData("../x.git", null)]
    [InlineData("--upload-pack=x@y:z.git", null)]
    [InlineData("ssh://-oProxyCommand=x/y.git", null)]
    [InlineData("git@-oProxyCommand=x:y.git", null)]
    [InlineData("https://example.com/...git", null)]
    [InlineData("sam@example.com", null)]
    [InlineData("", null)]
    public void Addresses_of_repositories_are_recognized(string text, string? name)
    {
        Assert.Equal(name is not null, GitAddress.TryParse(text, out var address));
        Assert.Equal(name, address?.Name);
        Assert.Equal(name is null ? null : text.Trim(), address?.Text);
    }

    [Theory]
    [InlineData(@"C:\x", true)]
    [InlineData("../x", true)]
    [InlineData("file:///c:/x", true)]
    [InlineData(@"\\server\x", true)]
    [InlineData("./a:b", true)]
    [InlineData("git@example.com:x", false)]
    [InlineData("https://example.com/x", false)]
    public void Local_addresses_are_recognized(string address, bool isLocal) => Assert.Equal(isLocal, GitCommands.IsLocal(address));

    // Clone

    private Task<GitResult> Clone(string address, string target, CancellationToken cancellation = default) =>
        GitClone.Run(_box.Runner, address, target, _reports.Add, cancellation);

    [Fact]
    public async Task Clone_creates_a_repository_without_running_its_programs()
    {
        var server = _box.Folder("server");
        _box.Init(server);
        _box.Write(".gitattributes", "* filter=evil\n", server);
        var latest = _box.Commit("a", repo: server);
        var target = Path.Combine(_box.Path, "copy");

        Assert.IsType<GitResult.Done>(await Clone(server, target));

        Assert.Equal(latest, Head(target));
        Assert.Equal("main", (await GitReader.ReadHead(await _box.Open(target), CancellationToken.None)).Branch);
        Assert.Contains("already", Assert.IsType<GitResult.Failed>(await Clone(server, target)).Message);
    }

    [Fact]
    public async Task Failed_clone_leaves_nothing_behind()
    {
        var target = Path.Combine(_box.Path, "copy");

        Assert.NotEqual("", Assert.IsType<GitResult.Failed>(await Clone(Path.Combine(_box.Path, "missing"), target)).Message);
        Assert.False(Path.Exists(target));
    }

    [Fact]
    public async Task Cancelled_clone_leaves_nothing_behind()
    {
        // A connection that never answers.
        using var server = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        server.Start();
        var target = Path.Combine(_box.Path, "copy");
        using var cancellation = new CancellationTokenSource();

        var clone = Clone($"http://localhost:{((System.Net.IPEndPoint)server.LocalEndpoint).Port}/x.git", target, cancellation.Token);
        using var client = await server.AcceptTcpClientAsync();
        cancellation.Cancel();

        Assert.IsType<GitResult.Cancelled>(await clone);
        Assert.False(Path.Exists(target));
    }

    [Theory]
    [InlineData("git@github.com:Leberkas-org/fex.git", "https://github.com/Leberkas-org/fex")]
    [InlineData("github.com:a/b", "https://github.com/a/b")]
    [InlineData("ssh://git@example.com:2222/a/b.git/", "https://example.com/a/b")]
    [InlineData("https://sam:secret@example.com:8443/a/b.git", "https://example.com:8443/a/b")]
    [InlineData("http://example.com/a%20b", "http://example.com/a%20b")]
    [InlineData("git@github-work:a/b.git", null)]
    [InlineData("git@ssh.dev.azure.com:v3/a/b/c", null)]
    [InlineData(@"C:\repos\a", null)]
    [InlineData("C:/repos/a", null)]
    [InlineData(@"\\server\share\a", null)]
    [InlineData("file:///C:/Windows/notepad.exe", null)]
    [InlineData("../a", null)]
    [InlineData("ext::sh -c x", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("ms-settings://a.b/c", null)]
    [InlineData("https://example.com", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Website_of_a_remote(string? remote, string? expected) => Assert.Equal(expected, GitAddress.WebsiteOf(remote)?.AbsoluteUri);
}
