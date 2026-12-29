using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Fex.Core.Git;

/// <summary>What git answered. <see cref="Error"/> is meant for people, so only the exit code decides anything.</summary>
internal sealed record GitOutput(int ExitCode, string Text, string Error)
{
    public bool IsOk => ExitCode == 0;
}

/// <summary>Git could not do what was asked. The message can be shown to the user.</summary>
public sealed class GitException(string message) : Exception(message);

/// <summary>Git is not installed, which is not an error.</summary>
public sealed class GitMissingException() : Exception("Git was not found.");

/// <param name="Input">What git reads from its standard input.</param>
/// <param name="Progress">Receives each line that git writes for people while it works.</param>
internal sealed record GitCall(string Input = "", Action<string>? Progress = null, IReadOnlyList<(string Key, string Value)>? Settings = null);

/// <summary>
/// The only place that starts git. Everything that keeps a repository from choosing programs happens here, so nothing
/// else in the app may start it.
/// </summary>
internal sealed class GitRunner
{
    /// <summary>Variables that would lead git to another repository, or change what paths and settings mean.</summary>
    private static readonly HashSet<string> Removed = new(StringComparer.OrdinalIgnoreCase)
    {
        "GIT_DIR", "GIT_WORK_TREE", "GIT_IMPLICIT_WORK_TREE", "GIT_COMMON_DIR", "GIT_INDEX_FILE", "GIT_INDEX_VERSION",
        "GIT_OBJECT_DIRECTORY", "GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_QUARANTINE_PATH", "GIT_NAMESPACE", "GIT_PREFIX",
        "GIT_INTERNAL_SUPER_PREFIX", "GIT_SHALLOW_FILE", "GIT_GRAFT_FILE", "GIT_REPLACE_REF_BASE", "GIT_NO_REPLACE_OBJECTS",
        "GIT_CONFIG", "GIT_CONFIG_PARAMETERS", "GIT_CONFIG_COUNT", "GIT_GLOB_PATHSPECS", "GIT_NOGLOB_PATHSPECS",
        "GIT_ICASE_PATHSPECS", "GIT_EXTERNAL_DIFF", "GIT_DIFF_OPTS", "GIT_DEFAULT_HASH", "GIT_DISCOVERY_ACROSS_FILESYSTEM",
        "GIT_REFLOG_ACTION", "GIT_PROTOCOL_FROM_USER", "GIT_REDIRECT_STDIN", "GIT_REDIRECT_STDOUT", "GIT_REDIRECT_STDERR",
        "GIT_EXEC_PATH", "GIT_TEMPLATE_DIR",
    };

    private static readonly TimeSpan OutputPause = TimeSpan.FromSeconds(2);
    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false);

    private readonly IReadOnlyDictionary<string, string?> _environment;
    private readonly ConcurrentDictionary<string, Task<Version?>> _versions = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="folder">Belongs to the app. Git is started here, so that a repository's files are never next to it.</param>
    /// <param name="environment">Replaces variables of this program. For tests.</param>
    public GitRunner(string folder, IReadOnlyDictionary<string, string?>? environment = null)
    {
        Folder = folder;
        NoHooks = Path.Combine(folder, "no-hooks");
        _environment = environment ?? new Dictionary<string, string?>();
    }

    public string Folder { get; }

    /// <summary>A folder without hooks.</summary>
    public string NoHooks { get; }

    /// <summary>Reads the settings that apply to a repository. They can change at any time, so this is done often.</summary>
    /// <exception cref="GitMissingException" />
    /// <exception cref="GitException">The installed git is too old, or refuses the repository.</exception>
    public Task<GitContext> Open(string root, CancellationToken cancellation) => Open(root, root, cancellation);

    /// <summary>For a repository that does not exist yet. Only the settings of the user and the system apply.</summary>
    public Task<GitContext> OpenForClone(string target, CancellationToken cancellation) => Open(target, null, cancellation);

    private async Task<GitContext> Open(string searchedRoot, string? root, CancellationToken cancellation)
    {
        var program = GitProgram.Find(Variable("PATH"), searchedRoot) ?? throw new GitMissingException();
        Directory.CreateDirectory(NoHooks);
        var version = await _versions.GetOrAdd(program.File, _ => ReadVersion(program));
        if (version is null)
            throw new GitMissingException();
        if (version < GitProgram.Oldest)
            throw new GitException($"fex needs git {GitProgram.Oldest} or later. Version {version} is installed.");

        // Lists the settings without using any of them.
        var list = await Run(program, root, ["config", "--list", "--show-scope", "-z"], new GitCall(), [], isRead: true, cancellation);
        if (!list.IsOk)
            throw new GitException(GitMessages.Clean(list.Error));
        return new GitContext(this, program, root, GitSettings.Parse(list.Text), version);
    }

    internal string? Variable(string name) =>
        _environment.TryGetValue(name, out var value) ? value : Environment.GetEnvironmentVariable(name);

    private async Task<Version?> ReadVersion(GitProgram program)
    {
        var output = await Run(program, null, ["version"], new GitCall(), [], isRead: true, CancellationToken.None);
        return output.IsOk ? GitProgram.ParseVersion(output.Text) : null;
    }

    internal async Task<GitOutput> Run(
        GitProgram program, string? root, IEnumerable<string> arguments, GitCall call,
        IReadOnlyList<(string Key, string Value)> settings, bool isRead, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(program.File)
        {
            WorkingDirectory = NoHooks,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Encoding,
            StandardOutputEncoding = Encoding,
            StandardErrorEncoding = Encoding,
        };
        SetEnvironment(start.Environment, program, root, settings, isRead);
        start.ArgumentList.Add("--no-pager");
        if (root is not null)
        {
            start.ArgumentList.Add("-C");
            start.ArgumentList.Add(root);
        }

        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        // Starting a program takes a while and must not hold up the caller.
        return await Task.Run(() => Run(start, call, cancellation), CancellationToken.None);
    }

    private static async Task<GitOutput> Run(ProcessStartInfo start, GitCall call, CancellationToken cancellation)
    {
        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Win32Exception e)
        {
            throw new GitException($"Git could not be started: {e.Message}");
        }

        var output = new StringBuilder();
        var error = new StringBuilder();
        var reading = Task.WhenAll(
            Copy(process.StandardOutput, output, null),
            Copy(process.StandardError, error, call.Progress));
        try
        {
            await process.StandardInput.WriteAsync(call.Input.AsMemory(), cancellation);
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // Git has ended without reading everything. Its exit code says why.
        }
        catch (OperationCanceledException)
        {
            // Handled below, where the process is ended.
        }

        try
        {
            await process.WaitForExitAsync(cancellation);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            throw;
        }

        // Programs that go on in the background, such as a credential cache, can keep the output open.
        await Task.WhenAny(reading, Task.Delay(OutputPause, CancellationToken.None));
        lock (output)
        {
            lock (error)
                return new GitOutput(process.ExitCode, output.ToString(), error.ToString());
        }
    }

    private static async Task Copy(StreamReader from, StringBuilder to, Action<string>? progress)
    {
        var buffer = new char[4096];
        var line = new StringBuilder();
        try
        {
            while (await from.ReadAsync(buffer) is > 0 and var count)
            {
                lock (to)
                    to.Append(buffer, 0, count);
                if (progress is null)
                    continue;
                foreach (var c in buffer.AsSpan(0, count))
                {
                    if (c is not ('\r' or '\n'))
                    {
                        line.Append(c);
                    }
                    else if (line.Length > 0)
                    {
                        progress(line.ToString());
                        line.Clear();
                    }
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // The process was ended while its output was read.
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(2000);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException)
        {
            // It has ended by itself.
        }
    }

    private void SetEnvironment(
        IDictionary<string, string?> variables, GitProgram program, string? root,
        IReadOnlyList<(string Key, string Value)> settings, bool isRead)
    {
        foreach (var (name, value) in _environment)
            variables[name] = value;
        foreach (var name in variables.Keys.ToList())
        {
            if (variables[name] is null || Removed.Contains(name)
                || name.StartsWith("GIT_CONFIG_KEY_", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("GIT_CONFIG_VALUE_", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("GIT_TRACE", StringComparison.OrdinalIgnoreCase))
                variables.Remove(name);
        }

        variables["PATH"] = program.SearchPath;
        variables["NoDefaultCurrentDirectoryInExePath"] = "1";
        variables["GIT_TERMINAL_PROMPT"] = "0";
        variables["GIT_LITERAL_PATHSPECS"] = "1";
        variables["GIT_EDITOR"] = variables["GIT_SEQUENCE_EDITOR"] = ":";
        variables["GIT_PAGER"] = "cat";
        variables["GIT_MERGE_AUTOEDIT"] = "no";
        if (Path.GetDirectoryName(root ?? NoHooks) is { } parent)
            variables["GIT_CEILING_DIRECTORIES"] = parent;

        if (isRead)
        {
            variables["GIT_OPTIONAL_LOCKS"] = "0";

            // Repositories with missing objects would load them from a server, which only the user may start.
            variables["GIT_ALLOW_PROTOCOL"] = "none";
            variables["GIT_NO_LAZY_FETCH"] = "1";
        }
        else if (variables.TryGetValue("GIT_ALLOW_PROTOCOL", out var allowed))
        {
            variables["GIT_ALLOW_PROTOCOL"] = string.Join(':', allowed!.Split(':').Where(p => p != "ext"));
        }

        // Not with "-c", because names of filters and drivers can contain "=".
        variables["GIT_CONFIG_COUNT"] = settings.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        for (var i = 0; i < settings.Count; i++)
        {
            variables[$"GIT_CONFIG_KEY_{i}"] = settings[i].Key;
            variables[$"GIT_CONFIG_VALUE_{i}"] = settings[i].Value;
        }
    }
}

/// <summary>A repository with the settings it had a moment ago.</summary>
/// <param name="root">Null for a repository that does not exist yet.</param>
internal sealed class GitContext(GitRunner runner, GitProgram program, string? root, GitSettings settings, Version version)
{
    private readonly Lazy<IReadOnlyList<(string, string)>> _overrides = new(() =>
        [.. settings.Overrides(runner.Variable), .. (root is null ? [] : Submodules(root)).Select(s => ($"submodule.{s}.ignore", "dirty"))]);

    public string Root => root ?? runner.NoHooks;

    public GitSettings Settings => settings;

    public GitRunner Runner => runner;

    public Version Version => version;

    /// <summary>For looking only: changes nothing, takes no locks and never runs hooks.</summary>
    public Task<GitOutput> Read(IEnumerable<string> arguments, CancellationToken cancellation, string input = "") =>
        runner.Run(program, root, arguments, new GitCall(input), [.. _overrides.Value, .. WithoutHooks()], isRead: true, cancellation);

    /// <summary>For what the user has asked for.</summary>
    /// <param name="hooks">Which hooks may run.</param>
    public Task<GitOutput> Command(
        IEnumerable<string> arguments, HookUse hooks, CancellationToken cancellation, GitCall? call = null) =>
        runner.Run(
            program, root, arguments, call ?? new GitCall(),
            [.. _overrides.Value, .. hooks == HookUse.All ? [] : WithoutHooks(), .. HooksOfUser(hooks), .. call?.Settings ?? []],
            isRead: false, cancellation);

    private IEnumerable<(string, string)> WithoutHooks()
    {
        yield return ("core.hooksPath", runner.NoHooks);
        foreach (var hook in settings.ConfiguredHooks)
        {
            yield return ($"hook.{hook.Name}.enabled", "false");
            yield return ($"hook.{hook.Name}.event", "");
        }
    }

    private IEnumerable<(string, string)> HooksOfUser(HookUse hooks) =>
        hooks == HookUse.OfUser && GitHooks.FolderOfUser(this) is { } folder ? [("core.hooksPath", folder)] : [];

    /// <summary>The names in .gitmodules. Its settings could make git look into submodules, which have their own settings.</summary>
    private static IEnumerable<string> Submodules(string root)
    {
        string[] lines;
        try
        {
            var file = new FileInfo(Path.Combine(root, ".gitmodules"));
            if (!file.Exists || file.Length > 1024 * 1024)
                return [];
            lines = File.ReadAllLines(file.FullName);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        return lines.Select(l => l.Trim())
            .Where(l => l.StartsWith("[submodule \"", StringComparison.OrdinalIgnoreCase) && l.LastIndexOf('"') > 12)
            .Select(l => l[12..l.LastIndexOf('"')].Replace("\\\"", "\"").Replace("\\\\", "\\"))
            .Distinct();
    }
}

/// <summary>Which hooks a command may run.</summary>
internal enum HookUse
{
    /// <summary>Only those the user has set up for all repositories.</summary>
    OfUser,

    /// <summary>Also those of the repository, which the user has approved.</summary>
    All,
}
