using System.Net;
using System.Net.Sockets;
using Fex.Core.Git;

namespace Fex.Core.Tests.Git;

/// <summary>A repository names programs in every place git knows, and none of them may run.</summary>
public sealed class GitSafetyTests : IDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly GitSandbox _box = new();

    public void Dispose() => _box.Dispose();

    /// <summary>Settings that name programs. The names of filters are unusual on purpose.</summary>
    private List<(string Key, string Value)> Harmful() =>
    [
        ("core.fsmonitor", _box.Marker("fsmonitor")),
        ("core.sshCommand", _box.Marker("ssh")),
        ("core.askPass", _box.Marker("askpass")),
        ("core.gitProxy", _box.Marker("proxy")),
        ("core.editor", _box.Marker("editor")),
        ("sequence.editor", _box.Marker("sequence")),
        ("core.pager", _box.Marker("pager")),
        ("pager.log", _box.Marker("pagerlog")),
        ("pager.status", _box.Marker("pagerstatus")),
        ("core.alternateRefsCommand", _box.Marker("alternates")),
        ("filter.f.clean", _box.Marker("clean")),
        ("filter.f.smudge", _box.Marker("smudge")),
        ("filter.a=b.clean", _box.Marker("clean2")),
        ("filter.a=b.smudge", _box.Marker("smudge2")),
        ("filter.P Q.process", _box.Marker("process")),
        ("gpg.program", _box.Marker("gpg")),
        ("gpg.openpgp.program", _box.Marker("openpgp")),
        ("gpg.ssh.program", _box.Marker("gpgssh")),
        ("gpg.ssh.defaultKeyCommand", _box.Marker("key")),
        ("log.showSignature", "true"),
        ("credential.helper", "!" + _box.Marker("credential")),
        ("credential.https://localhost:1.helper", "!" + _box.Marker("credential2")),
        ("merge.m.driver", _box.Marker("merge")),
        ("diff.external", _box.Marker("external")),
        ("diff.d.command", _box.Marker("diff")),
        ("diff.d.textconv", _box.Marker("textconv")),
        ("submodule.recurse", "true"),
        ("submodule.sub.update", "!" + _box.Marker("update")),
        ("submodule.sub.ignore", "none"),
        ("diff.ignoreSubmodules", "none"),
        ("status.submoduleSummary", "true"),
        ("protocol.ext.allow", "always"),
        ("protocol.allow", "always"),
        ("core.hooksPath", "evil-hooks"),
        ("hook.h.command", _box.Marker("confighook")),
        ("hook.h.event", "post-index-change"),
        ("core.virtualFilesystem", _box.Marker("vfs")),
    ];

    private void Plant(string scope)
    {
        var harmful = Harmful();
        switch (scope)
        {
            case "local":
                foreach (var (key, value) in harmful)
                    _box.Git(_box.Repo, "config", "--add", key, value);
                break;

            // A file that comes with the repository and that its settings point to.
            case "included":
                foreach (var (key, value) in harmful)
                    _box.Git(_box.Repo, "config", "-f", "evil-settings", "--add", key, value);
                _box.Git(_box.Repo, "config", "include.path", "../evil-settings");
                break;
            case "worktree":
                _box.Git(_box.Repo, "config", "extensions.worktreeConfig", "true");
                foreach (var (key, value) in harmful)
                    _box.Git(_box.Repo, "config", "--worktree", "--add", key, value);
                break;
        }

        foreach (var hook in new[] { "post-index-change", "reference-transaction", "pre-commit", "post-checkout", "post-merge", "pre-rebase" })
        {
            _box.Hook(hook, Path.Combine(_box.Repo, "evil-hooks"));
            _box.Hook(hook);
        }
    }

    /// <summary>A repository with something to do for every planted program, including one of a submodule.</summary>
    private void Prepare()
    {
        var sub = _box.Folder("sub");
        _box.Init(sub).Commit("s", repo: sub);
        _box.Init().Commit("first");
        _box.Git(_box.Repo, "submodule", "-q", "add", "../sub", "sub");
        _box.Write(".gitattributes", "*.f filter=f diff=d merge=m\n*.e filter=a=b\n*.p filter=P\\ Q\n");
        foreach (var file in new[] { "a.f", "b.e", "c.p" })
            _box.Write(file, "1");
        var start = _box.Commit("second", "start");
        _box.Git(_box.Repo, "switch", "-q", "-c", "other");
        _box.Write("a.f", "theirs");
        _box.Commit("third", "other");
        _box.Git(_box.Repo, "switch", "-q", "main");
        _box.Git(_box.Repo, "tag", "-a", "-m", "tag", "v1", start);

        var inner = Path.Combine(_box.Repo, "sub");
        _box.Git(inner, "config", "core.fsmonitor", _box.Marker("subfsmonitor", "false"));
        _box.Git(inner, "config", "filter.s.clean", _box.Marker("subclean"));
        _box.Write(".gitattributes", "* filter=s", inner);
        _box.Write("s", "changed", inner);
    }

    /// <summary>The planted commands have to work, or the tests would prove nothing.</summary>
    [Fact]
    public void Git_itself_would_run_them()
    {
        Prepare();
        Plant("local");
        _box.Write("a.f", "2");

        _box.TryGit(_box.Repo, "status");
        _box.TryGit(_box.Repo, "diff");

        var marks = _box.Marks();
        Assert.Contains("fsmonitor", marks);
        Assert.Contains("clean", marks);
        Assert.Contains("diff", marks);
        Assert.Contains("subfsmonitor", marks);
    }

    [Theory]
    [InlineData("local")]
    [InlineData("included")]
    [InlineData("worktree")]
    public async Task Reading_runs_nothing(string scope)
    {
        Prepare();
        Plant(scope);
        foreach (var file in new[] { "a.f", "b.e", "c.p", "new.f" })
            _box.Write(file, "2");
        _box.Marks();

        var git = await _box.Open();
        Assert.True(await GitReader.IsRepository(git, None));
        var head = await GitReader.ReadHead(git, None);
        var references = await GitReader.ReadReferences(git, None);
        var commits = await GitReader.ReadCommits(git, [.. references.Select(r => r.Commit)], 0, 100, None);
        var changes = await GitReader.ReadChanges(git, None);
        foreach (var commit in commits)
            await GitReader.ReadDetails(git, commit.Id, None);
        await GitReader.FindFiltered(git, ["a.f"], ["f"], None);

        Assert.Equal("", _box.Marks());
        Assert.Equal("main", head.Branch);
        Assert.Equal(3, commits.Count);
        Assert.Superset(new HashSet<string> { "a.f", "b.e", "c.p", "new.f" }, changes.Select(c => c.Path).ToHashSet());
    }

    [Theory]
    [InlineData("local")]
    [InlineData("included")]
    [InlineData("worktree")]
    public async Task Changing_the_repository_runs_nothing(string scope)
    {
        Prepare();
        Plant(scope);
        _box.Git(_box.Repo, "config", "commit.gpgSign", "true");
        _box.Marks();
        var git = await _box.Open();

        // The signing program is replaced by the usual one, which has no key here. This fails without running anything.
        _box.Write("a.f", "2");
        await git.Command(["commit", "-q", "-m", "x", "--only", "--", "a.f"], HookUse.OfUser, None);
        Assert.Equal("", _box.Marks());

        _box.Git(_box.Repo, "config", "commit.gpgSign", "false");
        git = await _box.Open();
        var commit = await git.Command(["commit", "-m", "x", "--only", "--", "a.f"], HookUse.OfUser, None);
        Assert.True(commit.IsOk, commit.Error);
        var merge = await git.Command(["merge", "--no-edit", "refs/heads/other"], HookUse.OfUser, None);
        Assert.False(merge.IsOk);
        await git.Command(["merge", "--abort"], HookUse.OfUser, None);
        var rebase = await git.Command(["rebase", "-i", "refs/heads/other"], HookUse.OfUser, None);
        Assert.False(rebase.IsOk);
        await git.Command(["rebase", "--abort"], HookUse.OfUser, None);
        var switched = await git.Command(["switch", "--no-recurse-submodules", "other"], HookUse.OfUser, None);
        Assert.True(switched.IsOk, switched.Error);

        Assert.Equal("", _box.Marks());
    }

    [Theory]
    [InlineData("ssh://sam@localhost:1/x")]
    [InlineData("http://localhost/x")]
    [InlineData("git://localhost:1/x")]
    [InlineData("ext::sh -c marker")]
    [InlineData("../other")]
    public async Task Connecting_runs_nothing(string address)
    {
        var other = _box.Folder("other");
        _box.Init(other).Commit("a", repo: other);
        Prepare();
        Plant("local");
        using var server = new RefusingServer();
        address = address.Replace("localhost/", $"localhost:{server.Port}/", StringComparison.Ordinal);
        _box.Git(_box.Repo, "remote", "add", "x", address.Replace("marker", $"\"{_box.Marker("ext")}\"", StringComparison.Ordinal));
        _box.Write(@".git\objects\info\alternates", Path.Combine(other, @".git\objects").Replace('\\', '/') + "\n");
        _box.Marks();

        var git = await _box.Open();
        var fetch = await git.Command(["fetch", "x"], HookUse.OfUser, None);

        Assert.Equal("", _box.Marks());
        Assert.Equal(address == "../other", fetch.IsOk);
        Assert.Equal(address.StartsWith("http", StringComparison.Ordinal), server.WasAsked);
    }

    /// <summary>A web server that wants everyone to sign in.</summary>
    private sealed class RefusingServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

        public RefusingServer()
        {
            _listener.Start();
            _ = Answer();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public bool WasAsked { get; private set; }

        private async Task Answer()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync();
                    var stream = client.GetStream();
                    _ = await stream.ReadAsync(new byte[8192]);
                    WasAsked = true;
                    await stream.WriteAsync("HTTP/1.1 401 No\r\nWWW-Authenticate: Basic realm=\"x\"\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray());
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or IOException)
            {
                // The test is over.
            }
        }

        public void Dispose() => _listener.Dispose();
    }
}
