using Fex.Core.Git;

namespace Fex.Core.Tests.Git;

/// <summary>Programs that the user has chosen keep working, and what cannot be replaced is refused.</summary>
public sealed class GitUserProgramTests : IDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly GitSandbox _box = new();

    public void Dispose() => _box.Dispose();

    [Fact]
    public async Task Remote_that_names_a_program_is_refused()
    {
        _box.Init();
        _box.Git(_box.Repo, "config", "remote.x.vcs", "evil");
        _box.Git(_box.Repo, "config", "remote.up.uploadpack", "evil");
        _box.Git(_box.Repo, "config", "remote.down.receivepack", "evil");
        _box.Git(_box.Repo, "config", "core.gitProxy", "evil");
        var settings = (await _box.Open()).Settings;

        Assert.Contains("remote.x.vcs", settings.Refuse("x", ["https://example.com"]));
        Assert.Contains("core.gitProxy", settings.Refuse("y", ["git://example.com"]));
        Assert.Contains("remote.up.uploadpack", settings.Refuse("up", ["https://example.com"]));
        Assert.Contains("remote.down.receivepack", settings.Refuse("down", ["https://example.com"]));
        Assert.Null(settings.Refuse("y", ["https://example.com"]));

        // Any command can connect in a partial clone.
        Assert.Null(settings.RefuseAll());
        _box.Git(_box.Repo, "config", "remote.x.promisor", "true");
        Assert.Contains("remote.x.vcs", (await _box.Open()).Settings.RefuseAll());
    }

    [Theory]
    [InlineData("", "required", "true", true)]
    [InlineData("", "clean", "x", false)]
    [InlineData("clean", "required", "true", false)]
    [InlineData("clean", "process", "x", true)]
    [InlineData("process", "process", "x", false)]
    public async Task Filters_that_only_the_repository_defines_are_missing(string ofUser, string name, string value, bool isMissing)
    {
        _box.Init();
        if (ofUser.Length > 0)
            _box.Git(_box.Repo, "config", "--global", $"filter.f.{ofUser}", "x");
        _box.Git(_box.Repo, "config", $"filter.f.{name}", value);

        Assert.Equal(isMissing ? ["f"] : [], (await _box.Open()).Settings.MissingFilters);
    }

    // Programs of the user

    [Fact]
    public async Task Programs_of_the_user_keep_working()
    {
        _box.Init().Commit("a");
        void Set(string key, string value) => _box.Git(_box.Repo, "config", "--global", "--add", key, value);
        Set("filter.f.clean", _box.Marker("clean"));
        Set("filter.f.required", "true");
        Set("gpg.program", Program("gpg", "echo '[GNUPG:] SIG_CREATED ' >&2; echo signature"));
        Set("commit.gpgSign", "true");

        // The repository names others for the same purposes.
        _box.Git(_box.Repo, "config", "filter.f.clean", _box.Marker("evilclean"));
        _box.Git(_box.Repo, "config", "filter.f.required", "true");
        _box.Git(_box.Repo, "config", "gpg.openpgp.program", Program("evilgpg", "exit 1"));
        _box.Write(".gitattributes", "*.f filter=f\n");
        _box.Write("x.f", "x");
        _box.Git(_box.Repo, "add", ".gitattributes");
        _box.Marks();

        var git = await _box.Open();
        Assert.Empty(git.Settings.MissingFilters);
        var add = await git.Command(["add", "x.f"], HookUse.OfUser, None);
        var commit = await git.Command(["commit", "-m", "signed"], HookUse.OfUser, None);

        Assert.True(add.IsOk && commit.IsOk, add.Error + commit.Error);
        Assert.Equal("clean gpg", _box.Marks());
        Assert.Contains("gpgsig signature", _box.Git(_box.Repo, "cat-file", "commit", "HEAD"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Credential_helpers_of_the_user_are_asked(bool repositoryNamesOne)
    {
        _box.Init();
        _box.Git(_box.Repo, "config", "--global", "credential.helper", "!" + _box.Marker("general", "true"));
        _box.Git(_box.Repo, "config", "--global", "credential.https://example.com.helper",
            "!" + _box.Marker("special", "echo username=sam; echo password=secret; true"));
        if (repositoryNamesOne)
            _box.Git(_box.Repo, "config", "credential.helper", "!" + _box.Marker("evil"));

        var git = await _box.Open();
        var answer = await git.Command(["credential", "fill"], HookUse.OfUser, None, new GitCall("protocol=https\nhost=example.com\n\n"));

        Assert.Contains("password=secret", answer.Text);
        Assert.Equal("general special", _box.Marks());
    }

    [Fact]
    public async Task Missing_sign_in_fails_instead_of_waiting()
    {
        _box.Init();
        var git = await _box.Open();

        var answer = await git.Command(["credential", "fill"], HookUse.OfUser, None, new GitCall("protocol=https\nhost=example.com\n\n"))
            .WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(answer.IsOk);
    }

    /// <summary>For settings that take a file instead of a command.</summary>
    private string Program(string name, string then)
    {
        var path = Path.Combine(_box.Path, name + ".sh");
        File.WriteAllText(path, $"#!/bin/sh\n{_box.Marker(name, then)}\n");
        return path.Replace('\\', '/');
    }
}
