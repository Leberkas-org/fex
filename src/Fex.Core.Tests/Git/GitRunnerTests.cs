using System.Diagnostics;
using Fex.Core.Git;

namespace Fex.Core.Tests.Git;

/// <summary>Which programs run, and with which surroundings.</summary>
public sealed class GitRunnerTests : IDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly GitSandbox _box = new();

    public void Dispose() => _box.Dispose();

    // Finding git

    private string Fake(string folder)
    {
        File.WriteAllText(Path.Combine(_box.Folder(folder), "git.exe"), "");
        return Path.Combine(_box.Path, folder);
    }

    [Fact]
    public void Git_comes_from_the_first_allowed_entry_of_the_path()
    {
        var (inside, first, second) = (Fake(@"repo\tools"), Fake("first"), Fake("second"));
        var link = Path.Combine(_box.Path, "link");
        Junction(link, inside);

        var found = GitProgram.Find($@".;tools;\tools;C:tools;{inside};{link};{_box.Repo};""{first}"";{second};;", _box.Repo);

        Assert.Equal(Path.Combine(first, "git.exe"), found!.File);
        Assert.Equal($"{first};{second}", found.SearchPath);
    }

    [Fact]
    public void Entry_that_leads_into_the_repository_is_ignored()
    {
        var inside = Fake(@"repo\tools");
        Junction(Path.Combine(_box.Path, "link"), inside);
        Junction(Path.Combine(_box.Path, "alias"), _box.Repo);

        Assert.Null(GitProgram.Find(Path.Combine(_box.Path, "link"), _box.Repo));
        Assert.Null(GitProgram.Find($@"{_box.Path}\alias\tools", _box.Repo));

        // Also if the repository itself was opened through a link.
        Assert.Null(GitProgram.Find(inside, Path.Combine(_box.Path, "alias")));
    }

    [Fact]
    public async Task Without_git_there_is_no_error()
    {
        _box.Init();
        _box.Environment["PATH"] = $".;{Fake(@"repo\tools")};{_box.Folder("empty")}";

        await Assert.ThrowsAsync<GitMissingException>(() => _box.Open());
    }

    [Theory]
    [InlineData("git version 2.35.1.windows.2\n", "2.35.1")]
    [InlineData("git version 2.50.0\n", "2.50.0")]
    [InlineData("git version 2.31.0-rc1", "2.31.0")]
    [InlineData("git version 3\n", null)]
    [InlineData("something else", null)]
    public void Version_is_read(string output, string? expected) =>
        Assert.Equal(expected, GitProgram.ParseVersion(output)?.ToString());

    // Surroundings

    [Fact]
    public async Task Inherited_variables_do_not_lead_to_another_repository()
    {
        var other = _box.Folder("other");
        _box.Init().Commit("a", "right");
        _box.Init(other).Commit("a", "wrong", other);
        foreach (var name in new[] { "GIT_DIR", "GIT_COMMON_DIR" })
            _box.Environment[name] = Path.Combine(other, ".git");
        _box.Environment["GIT_WORK_TREE"] = other;
        _box.Environment["GIT_INDEX_FILE"] = Path.Combine(other, @".git\index");
        _box.Environment["GIT_CONFIG_COUNT"] = "1";
        _box.Environment["GIT_CONFIG_KEY_0"] = "alias.x";
        _box.Environment["GIT_CONFIG_VALUE_0"] = "status";

        var git = await _box.Open();

        Assert.True(await GitReader.IsRepository(git, None));
        Assert.Equal("right", (await git.Read(["log", "--format=%s"], None)).Text.Trim());
        Assert.Null(git.Settings.Last("alias.x"));
    }

    [Fact]
    public async Task Folder_around_the_repository_is_not_used_instead()
    {
        _box.Init(_box.Path);

        await Assert.ThrowsAsync<GitException>(async () => await GitReader.IsRepository(await _box.Open(), None));
    }

    [Fact]
    public async Task Unusual_names_reach_git_unchanged()
    {
        _box.Init();
        string[] names = ["-n", "a b", "*.txt", "grüße \u732b.txt", "it's (1) & more %PATH%", ":(top)x"];
        foreach (var name in names.Where(n => n != "*.txt" && !n.StartsWith(':')))
            _box.Write(name, "x");
        _box.Commit("other");
        _box.Git(_box.Repo, "update-ref", "refs/heads/-x", "HEAD");

        var git = await _box.Open();
        var filtered = await git.Read(["ls-files", "-z", "--", "a b", "grüße \u732b.txt", "*.txt", "it's (1) & more %PATH%", "-n"], None);
        var branch = await git.Read(["rev-parse", "--verify", "-q", "refs/heads/-x"], None);

        Assert.Equal(["-n", "a b", "grüße \u732b.txt", "it's (1) & more %PATH%"],
            filtered.Text.Split('\0', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
        Assert.True(branch.IsOk);
    }

    [Fact]
    public async Task Cancelling_ends_all_programs()
    {
        _box.Init();
        var pid = Path.Combine(_box.Path, "pid").Replace('\\', '/');

        // Git starts a shell, which starts another program.
        _box.Git(_box.Repo, "config", "alias.wait", $"!sh -c 'cat /proc/$$/winpid > \"{pid}\"; sleep 60; true'");
        var git = await _box.Open();
        using var cancellation = new CancellationTokenSource();
        var call = git.Command(["wait"], HookUse.OfUser, cancellation.Token);
        var watch = Stopwatch.StartNew();
        while (!(File.Exists(pid) && new FileInfo(pid).Length > 0))
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), "did not start");
            await Task.Delay(20);
        }

        await Task.Delay(100);
        var id = int.Parse(File.ReadAllText(pid), System.Globalization.CultureInfo.InvariantCulture);
        watch.Restart();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30));
        await Task.Delay(200);
        Assert.DoesNotContain(Process.GetProcesses(), p => p.Id == id);
    }

    [Fact]
    public async Task Program_that_stays_in_the_background_does_not_hold_up_the_answer()
    {
        _box.Init();
        _box.Git(_box.Repo, "config", "alias.leave", "!sleep 60 & echo done");
        var git = await _box.Open();
        var watch = Stopwatch.StartNew();

        Assert.Equal("done", (await git.Command(["leave"], HookUse.OfUser, None)).Text.Trim());

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"{watch.Elapsed}");
    }

    [Theory]
    [InlineData("fatal: unable to access 'https://sam:p@ss:w@example.com/x.git/': no", "fatal: unable to access 'https://example.com/x.git/': no")]
    [InlineData("Receiving: 10%\rReceiving: 100%, done.\r\n\nnext", "Receiving: 100%, done.\nnext")]
    [InlineData("mail sam@example.com", "mail sam@example.com")]
    public void Messages_are_cleaned(string text, string expected) => Assert.Equal(expected, GitMessages.Clean(text));

    internal static void Junction(string link, string target)
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, target])
            { CreateNoWindow = true, RedirectStandardOutput = true })!;
        process.WaitForExit();
        Assert.True(Directory.Exists(link));
    }
}
