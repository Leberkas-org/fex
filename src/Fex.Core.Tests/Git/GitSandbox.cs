using System.Diagnostics;
using System.Text;
using Fex.Core.Git;

namespace Fex.Core.Tests.Git;

/// <summary>
/// A folder for repositories, with git settings of its own instead of those of whoever runs the tests. Other programs that
/// use a repository are played by <see cref="Git"/>, which has none of the app's precautions.
/// </summary>
public sealed class GitSandbox : IDisposable
{
    private readonly TempFolder _temp = new();

    public GitSandbox()
    {
        System.IO.File.WriteAllText(GlobalFile, """
            [user]
                name = Sam Example
                email = sam@example.com
            [init]
                defaultBranch = main
            [core]
                autocrlf = false
            [protocol "file"]
                allow = always

            """);
        System.IO.File.WriteAllText(System.IO.Path.Combine(Path, "system"), "");
        Repo = Folder("repo");
        Environment = new Dictionary<string, string?>
        {
            ["GIT_CONFIG_GLOBAL"] = GlobalFile,
            ["GIT_CONFIG_SYSTEM"] = System.IO.Path.Combine(Path, "system"),
            ["GIT_CONFIG_NOSYSTEM"] = null,
            ["HOME"] = Path,
            ["GIT_ASKPASS"] = null,
            ["SSH_ASKPASS"] = null,
        };
        Runner = NewRunner();
    }

    /// <summary>Whether whoever starts the tests allows those that push between temporary folders.</summary>
    public static bool IsPushAllowed => System.Environment.GetEnvironmentVariable("FEX_PUSH_TESTS") == "1";

    public string Path => _temp.Path;

    public string GlobalFile => System.IO.Path.Combine(Path, "global");

    /// <summary>The usual place for a repository. Empty until <see cref="Init"/>.</summary>
    public string Repo { get; }

    public Dictionary<string, string?> Environment { get; }

    internal GitRunner Runner { get; }

    /// <summary>Commands planted in settings add their name to this file.</summary>
    private string MarkerFile => System.IO.Path.Combine(Path, "marker");

    internal GitRunner NewRunner() => new(System.IO.Path.Combine(Path, "app"), Environment);

    public string Folder(string name) => Directory.CreateDirectory(System.IO.Path.Combine(Path, name)).FullName;

    /// <summary>A shell command that leaves a trace and then acts as if it had worked.</summary>
    public string Marker(string name, string then = "cat") => $"echo {name} >> '{MarkerFile.Replace('\\', '/')}'; {then}";

    /// <summary>Which planted commands have run since the last call.</summary>
    public string Marks()
    {
        if (!System.IO.File.Exists(MarkerFile))
            return "";
        var marks = string.Join(' ', System.IO.File.ReadAllLines(MarkerFile).Distinct().Order(StringComparer.Ordinal));
        System.IO.File.Delete(MarkerFile);
        return marks;
    }

    public GitSandbox Init(string? repo = null)
    {
        Git(repo ?? Repo, "init", "-q");
        return this;
    }

    public string Write(string name, string content, string? repo = null)
    {
        var path = System.IO.Path.Combine(repo ?? Repo, name);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    /// <summary>Changes a file and commits everything. The id of the commit is returned.</summary>
    public string Commit(string file, string message = "message", string? repo = null)
    {
        repo ??= Repo;
        Write(file, Guid.NewGuid().ToString(), repo);
        Git(repo, "add", "-A");
        Git(repo, "commit", "-q", "-m", message);
        return Git(repo, "rev-parse", "HEAD");
    }

    /// <summary>Plants a hook that leaves a trace.</summary>
    public void Hook(string name, string? folder = null, string then = "exit 0") =>
        Write(name, $"#!/bin/sh\n{Marker(name, then)}\n", folder ?? System.IO.Path.Combine(Repo, @".git\hooks"));

    /// <summary>What a user would do in a terminal. Fails the test if git does.</summary>
    public string Git(string repo, params string[] arguments)
    {
        var (exit, output, error) = TryGit(repo, arguments);
        Assert.True(exit == 0, $"git {string.Join(' ', arguments)}: {error}");
        return output;
    }

    public (int ExitCode, string Output, string Error) TryGit(string repo, params string[] arguments)
    {
        var start = new ProcessStartInfo("git", arguments)
        {
            WorkingDirectory = repo, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var (name, value) in Environment)
            start.Environment[name] = value;
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output.TrimEnd('\n'), error.Result);
    }

    internal Task<GitContext> Open(string? repo = null) => Runner.Open(repo ?? Repo, CancellationToken.None);

    public void Dispose()
    {
        // Git marks its files as read-only, which keeps Windows from deleting them.
        foreach (var file in new DirectoryInfo(Path).EnumerateFiles("*", new EnumerationOptions
                 { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
        {
            if (file.IsReadOnly)
                file.IsReadOnly = false;
        }

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                _temp.Dispose();
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 40)
            {
                Thread.Sleep(50);
            }
        }
    }
}
