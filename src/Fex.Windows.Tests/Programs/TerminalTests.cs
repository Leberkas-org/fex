using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Fex.Core.Programs;
using Fex.Core.Tests;
using Fex.Windows.Claude;
using Fex.Windows.Programs;

namespace Fex.Windows.Tests.Programs;

public sealed class TerminalTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly Dictionary<string, string> _environment = new(StringComparer.OrdinalIgnoreCase);
    private string? _git;

    public void Dispose() => _temp.Dispose();

    // Finding programs

    private string Install(string folder, string name)
    {
        _temp.Folder(folder);
        return _temp.File($@"{folder}\{name}");
    }

    private ConsolePrograms Find(params string[] path)
    {
        _environment["PATH"] = string.Join(';', path.Select(f => Path.Combine(_temp.Path, f)));
        _environment["ProgramFiles"] = Path.Combine(_temp.Path, "all");
        _environment["USERPROFILE"] = Path.Combine(_temp.Path, "user");
        return new Terminal(() => _environment, () => _git).Find();
    }

    [Fact]
    public void Newest_powershell_is_preferred()
    {
        var windows = Find("a").PowerShell;
        Assert.EndsWith(@"\WindowsPowerShell\v1.0\powershell.exe", windows, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(windows));
        _temp.Folder("all");
        _temp.Folder(@"all\PowerShell");
        var installed = Install(@"all\PowerShell\7", "pwsh.exe");
        Assert.Equal(installed, Find("a").PowerShell);
        Assert.Equal(Install("a", "pwsh.exe"), Find("a").PowerShell);
    }

    [Fact]
    public void Claude_code_is_found_in_every_place()
    {
        Assert.Null(Find("a", "b").ClaudeCode);

        // PowerShell may refuse to run it, so it does not count.
        Install("a", "claude.ps1");
        Assert.Null(Find("a", "b").ClaudeCode);
        _temp.Folder("user");
        _temp.Folder(@"user\.local");
        Assert.Equal(Install(@"user\.local\bin", "claude.exe"), Find("a", "b").ClaudeCode);
        Assert.Equal(Install("b", "claude.exe"), Find("a", "b").ClaudeCode);
        Assert.Equal(Install("a", "claude.cmd"), Find("a", "b").ClaudeCode);
    }

    [Fact]
    public void Python_of_the_store_does_not_count()
    {
        _temp.Folder("Microsoft");
        Install(@"Microsoft\WindowsApps", "python.exe");
        Assert.Null(Find(@"Microsoft\WindowsApps").Python);
        Assert.Null(Find(@"Microsoft\WindowsApps\").Python);
        Assert.Equal(Install("a", "python.exe"), Find(@"Microsoft\WindowsApps", "a").Python);
        Assert.Equal(Install("b", "py.exe"), Find(@"Microsoft\WindowsApps", "a", "b").Python);
    }

    [Fact]
    public void Only_bash_of_git_counts()
    {
        Install("a", "bash.exe");
        Assert.Null(Find("a").GitBash);
        _git = Path.Combine(_temp.Path, "Git");
        Assert.Null(Find("a").GitBash);
        _temp.Folder("Git");
        Assert.Equal(Install(@"Git\bin", "bash.exe"), Find("a").GitBash);
    }

    [Fact]
    public void Runner_of_a_script()
    {
        var all = new ConsolePrograms("p", "c", "y", "b");
        Assert.Equal(
            ["PowerShell", "Command Prompt", "Command Prompt", "Python", "Git Bash", null, null, null],
            new[] { "a.PS1", "a.bat", "a.cmd", "a.py", "a.sh", "a.js", "a.psm1", "ps1" }.Select(all.RunnerOf));
        var none = new ConsolePrograms("p");
        Assert.Equal([null, null], new[] { "a.py", "a.sh" }.Select(none.RunnerOf));
    }

    // Environment

    [Fact]
    public void Environment_is_that_of_the_user_and_not_of_this_process()
    {
        string[] foreign = ["CLAUDECODE", "CLAUDE_CODE_SESSION_ID", "VSCODE_IPC_HOOK_CLI", "ELECTRON_RUN_AS_NODE"];
        var before = foreign.Select(Environment.GetEnvironmentVariable).ToList();
        foreach (var name in foreign)
            Environment.SetEnvironmentVariable(name, "1");
        try
        {
            var start = new Terminal().PreparePowerShell(new Terminal().Find(), _temp.Path);
            Assert.All(foreign, n => Assert.False(start.Environment.ContainsKey(n), n));
            Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), start.Environment["USERPROFILE"], ignoreCase: true);
            Assert.Contains(@"\system32", start.Environment["Path"], StringComparison.OrdinalIgnoreCase);
            Assert.NotEmpty(start.Environment["SystemRoot"]!);
        }
        finally
        {
            for (var i = 0; i < foreign.Length; i++)
                Environment.SetEnvironmentVariable(foreign[i], before[i]);
        }
    }

    // Starting. Everything runs for real, but without a window.

    public static TheoryData<string> Names =>
    [
        "plain", "a b", "x&y", "100%PATH%", "a!PATH!b", "c^d", "it's", "semi;colon", "br[ack]et", "Grüße 日本", "$env;`x (1), =a", "%FEX_SCRIPT%",
    ];

    /// <summary>Starts it, types a command that writes the current folder to a file, and waits for the end.</summary>
    private static async Task<string> RunAndType(ProcessStartInfo start, string file, bool isCommandPrompt = false)
    {
        (start.CreateNoWindow, start.RedirectStandardInput, start.RedirectStandardOutput, start.RedirectStandardError) = (true, true, true, true);
        start.Environment["FEX_TEST_TYPED"] = file;
        using var process = Process.Start(start)!;
        try
        {
            var output = Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
            await process.StandardInput.WriteLineAsync(isCommandPrompt
                ? "echo typed> \"%FEX_TEST_TYPED%\""
                : "[IO.File]::WriteAllText($env:FEX_TEST_TYPED, $PWD.ProviderPath)");
            process.StandardInput.Close();
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
            return string.Join('\n', await output);
        }
        finally
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task Powershell_and_claude_code_open_in_the_folder(string name)
    {
        var folder = _temp.Folder(name).Path;
        var typed = Path.Combine(_temp.Path, "typed");
        var terminal = new Terminal();
        var programs = terminal.Find();
        await RunAndType(terminal.PreparePowerShell(programs, folder), typed);
        Assert.Equal(folder, await File.ReadAllTextAsync(typed));

        // A stand-in, which ends with an error.
        File.Delete(typed);
        var session = Path.Combine(_temp.Path, "session");
        var claude = _temp.File("claude.cmd", $"@cd> \"{session}\"\r\n@echo some problem\r\n@exit 1\r\n");
        var output = await RunAndType(terminal.PrepareClaudeCode(programs with { ClaudeCode = claude }, folder), typed);
        Assert.True(File.Exists(session), output);
        Assert.Contains("some problem", output, StringComparison.Ordinal);
        Assert.Equal(folder, await File.ReadAllTextAsync(typed));
    }

    /// <summary>
    /// A stand-in for Claude Code that writes down its arguments. It lists an old session in the folder, a new one there and a
    /// newer one elsewhere.
    /// </summary>
    private ConsolePrograms WithClaude(ConsolePrograms programs, string folder, int startResult)
    {
        var later = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeMilliseconds();
        var sessions = new[] { ("old", folder, 1L), ("new", folder, later), ("other", @"C:\", later + 1) }
            .Select(s => new { id = s.Item1, cwd = s.Item2, startedAt = s.Item3, kind = "background" });
        var list = _temp.File("list.json", JsonSerializer.Serialize(sessions));
        var log = Path.Combine(_temp.Path, "log");
        return programs with
        {
            ClaudeCode = _temp.File("claude.cmd", $"@echo %*>> \"{log}\"\r\n@if %1==agents type \"{list}\"\r\n@if %1==--bg exit /b {startResult}\r\n@exit /b 0\r\n"),
        };
    }

    [Theory]
    [MemberData(nameof(Names))]
    public async Task New_session_is_started_in_the_folder_and_shown(string name)
    {
        var folder = _temp.Folder(name).Path;
        var typed = Path.Combine(_temp.Path, "typed");
        var settings = new SessionSettings(_temp.Path, "data");
        var terminal = new Terminal(settings);
        var programs = WithClaude(terminal.Find(), folder, startResult: 0);
        var output = await RunAndType(terminal.PrepareNewSession(programs, folder), typed);
        Assert.Equal(folder, await File.ReadAllTextAsync(typed));
        var log = Path.Combine(_temp.Path, "log");
        Assert.True(File.Exists(log), output);
        Assert.Equal([$"--bg --settings {settings.FilePath}", "agents --json", "attach new"], (await File.ReadAllLinesAsync(log)).Select(l => l.Replace("\"", "").Trim()));

        File.Delete(log);
        await RunAndType(terminal.PrepareSession(programs, folder, "5a-b"), typed);
        Assert.Equal("attach 5a-b", (await File.ReadAllTextAsync(log)).Trim());
    }

    [Fact]
    public async Task Session_that_does_not_start_is_not_shown()
    {
        var typed = Path.Combine(_temp.Path, "typed");
        var terminal = new Terminal(new SessionSettings(_temp.Path, "data"));
        await RunAndType(terminal.PrepareNewSession(WithClaude(terminal.Find(), _temp.Path, startResult: 1), _temp.Path), typed);
        Assert.StartsWith("--bg", Assert.Single(await File.ReadAllLinesAsync(Path.Combine(_temp.Path, "log"))), StringComparison.Ordinal);
        Assert.True(File.Exists(typed));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public Task Scripts_of_every_type_run_once_in_their_folder(string name) => RunAll(name, p => p);

    [Theory]
    [InlineData("a b")]
    [InlineData("100%PATH% & [x]")]
    public Task Scripts_on_a_network_share(string name)
    {
        // The administrative share of this computer. Without the right to use it there is nothing to test.
        string ToShare(string path) => $@"\\localhost\{path[0]}${path[2..]}";
        Assert.SkipUnless(Directory.Exists(ToShare(_temp.Path)), "No access to a share");
        return RunAll(name, ToShare);
    }

    private async Task RunAll(string name, Func<string, string> map)
    {
        // Each appends the current folder to a file beside it, prints something and ends with "exit".
        (string Extension, string Text)[] scripts =
        [
            (".ps1", "[IO.File]::AppendAllText(\"$PSCommandPath.out\", \"$($PWD.ProviderPath)`n\")\r\n'printed'\r\nexit 3\r\n"),
            (".bat", "@cd>> \"%~f0.out\"\r\n@echo printed\r\n@exit 3\r\n"),
            (".cmd", "@cd>> \"%~f0.out\"\r\n@echo printed\r\n@exit 3\r\n"),
            (".py", "import os, sys\nopen(os.path.abspath(sys.argv[0]) + '.out', 'a', encoding='utf-8').write(os.getcwd() + '\\n')\nprint('printed')\nsys.exit(3)\n"),
            (".sh", "cygpath -w \"$PWD\" >> \"$0.out\"\necho printed\nexit 3\n"),
        ];
        var folder = map(_temp.Folder(name).Path);
        var terminal = new Terminal();
        var programs = terminal.Find();
        await Task.WhenAll(scripts.Where(s => programs.RunnerOf(s.Extension) is not null).Select(async s =>
        {
            var script = Path.Combine(folder, name + s.Extension);
            await File.WriteAllTextAsync(script, s.Text, new UTF8Encoding(false));
            var typed = Path.Combine(_temp.Path, "typed" + s.Extension);
            var isBatch = s.Extension is ".bat" or ".cmd";
            var output = await RunAndType(terminal.PrepareScript(programs, script), typed, isBatch);

            Assert.True(File.Exists(script + ".out"), $"{s.Extension} did not run: {output}");
            var current = (await File.ReadAllLinesAsync(script + ".out", isBatch ? Encoding.Latin1 : Encoding.UTF8)).Single(l => l.Length > 0);
            if (isBatch)
            {
                // In the character set of the console. On a share, a drive letter that is gone again stands for it.
                Assert.Equal(folder.StartsWith(@"\\", StringComparison.Ordinal), !current.StartsWith(folder[..2], StringComparison.OrdinalIgnoreCase));
                if (name.All(char.IsAscii))
                    Assert.EndsWith("\\" + name, current, StringComparison.Ordinal);
            }
            else
            {
                Assert.Equal(folder, current, ignoreCase: true);
            }

            Assert.Contains("printed", output, StringComparison.Ordinal);
            Assert.True(File.Exists(typed), $"{s.Extension} closed its window: {output}");
        }));
    }

    [Fact]
    public async Task What_cannot_be_started_gives_the_reason()
    {
        var terminal = new Terminal();
        var programs = terminal.Find();
        var gone = Path.Combine(_temp.Path, "gone");
        Assert.Contains("folder", await terminal.OpenPowerShell(programs, gone), StringComparison.Ordinal);
        Assert.Contains("file", await terminal.Run(programs, gone + ".ps1"), StringComparison.Ordinal);
        Assert.NotNull(await terminal.Run(programs with { Python = null }, _temp.File("a.py")));
        Assert.NotNull(await terminal.StartClaudeCode(programs with { ClaudeCode = null }, _temp.Path));
        Assert.NotEmpty((await terminal.OpenPowerShell(programs with { PowerShell = gone }, _temp.Path))!);
    }

    [Fact]
    public void Execution_policy_is_left_alone()
    {
        var terminal = new Terminal();
        var start = terminal.PrepareScript(terminal.Find(), _temp.File("a.ps1"));
        Assert.DoesNotContain(start.ArgumentList, a => a.Contains("policy", StringComparison.OrdinalIgnoreCase) || a.StartsWith("-e", StringComparison.OrdinalIgnoreCase));
    }

    // Downloaded files

    [Theory]
    [InlineData(null, false)]
    [InlineData("[ZoneTransfer]\r\nZoneId=3\r\nHostUrl=https://example.com/a.ps1\r\n", true)]
    [InlineData("[ZoneTransfer]\r\nZoneId=4\r\n", true)]
    [InlineData("[ZoneTransfer]\r\nZoneId=0\r\n", false)]
    [InlineData("[ZoneTransfer]\r\nZoneId=2", false)]
    [InlineData("", true)]
    [InlineData("nonsense", true)]
    [InlineData("ZoneId=99999999999999", true)]
    public async Task Mark_of_a_downloaded_file(string? mark, bool isDownloaded)
    {
        var file = _temp.File("a b.ps1");
        if (mark is not null)
            await File.WriteAllTextAsync(file + ":Zone.Identifier", mark);
        Assert.Equal(isDownloaded, await new Terminal().IsDownloaded(file));
    }

    [Fact]
    public void Mark_that_cannot_be_read()
    {
        Assert.True(Terminal.IsMarked(() => throw new UnauthorizedAccessException()));
        Assert.True(Terminal.IsMarked(() => throw new IOException("in use")));

        // What Windows says on a drive without such marks.
        Assert.False(Terminal.IsMarked(() => throw new IOException("name", unchecked((int)0x8007007B))));
    }
}
