using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Fex.Core.Programs;
using Fex.Windows.Claude;
using Microsoft.Win32;

namespace Fex.Windows.Programs;

/// <summary>
/// Starts console programs. Windows shows them in the user's default terminal. Paths are handed over in variables and never
/// become part of a command, because each shell gives other characters a meaning.
/// </summary>
/// <param name="readEnvironment">The variables for started programs. Programs are searched in their PATH.</param>
/// <param name="readGitFolder">Where Git for Windows is installed, or null.</param>
/// <param name="sessionSettings">For new sessions of Claude Code in the background. Without it, none can be started.</param>
public sealed partial class Terminal(
    Func<IReadOnlyDictionary<string, string>> readEnvironment, Func<string?> readGitFolder, SessionSettings? sessionSettings = null) : ITerminal
{
    private const string Folder = "FEX_FOLDER", Script = "FEX_SCRIPT", Program = "FEX_PROGRAM", Command = "FEX_RUN",
        Settings = "FEX_SETTINGS", Session = "FEX_SESSION";

    // As a working directory, Windows PowerShell would not accept a folder with brackets in its name.
    private const string GoToFolder = $"Set-Location -LiteralPath $env:{Folder}";

    /// <summary>
    /// Claude Code chooses the id of a session and prints it, but without a terminal for its output it could not ask whether the
    /// user trusts the folder. So the new session is looked up afterwards. PowerShell can misread other than English letters in
    /// its folder, and then the newest one counts.
    /// </summary>
    private const string StartSession = $"{GoToFolder}; $t = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds(); & $env:{Program} --bg --settings $env:{Settings}; "
        + $"if ($LASTEXITCODE -eq 0) {{ $s = (& $env:{Program} agents --json | Out-String | ConvertFrom-Json) | ForEach-Object {{ $_ }} "
        + "| Where-Object { $_.kind -eq 'background' -and $_.startedAt -ge $t } "
        + $"| Sort-Object {{ $_.cwd -eq $env:{Folder} }}, startedAt | Select-Object -Last 1; if ($s) {{ & $env:{Program} attach $s.id }} }}";

    public Terminal(SessionSettings? sessionSettings = null)
        : this(UserEnvironment.Read, ReadGitFolder, sessionSettings)
    {
    }

    public ConsolePrograms Find()
    {
        var environment = readEnvironment();
        string[] path = [.. (environment.GetValueOrDefault("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(f => f.Trim('"')).Where(Path.IsPathFullyQualified)];

        // The alias there may only open the Microsoft Store.
        var withoutStore = path.Where(f => !f.TrimEnd('\\').EndsWith(@"\Microsoft\WindowsApps", StringComparison.OrdinalIgnoreCase));
        return new ConsolePrograms(
            In(path, "pwsh.exe") ?? Below("ProgramFiles", @"PowerShell\7\pwsh.exe")
                ?? Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            path.Select(f => In([f], "claude.exe") ?? In([f], "claude.cmd")).FirstOrDefault(p => p is not null)
                ?? Below("USERPROFILE", @".local\bin\claude.exe"),
            In(path, "py.exe") ?? In(withoutStore, "python.exe"),
            readGitFolder() is { } git ? In([git], @"bin\bash.exe") : null);

        static string? In(IEnumerable<string> folders, string name) => folders.Select(f => Path.Combine(f, name)).FirstOrDefault(File.Exists);

        string? Below(string variable, string name) => environment.GetValueOrDefault(variable) is { Length: > 0 } folder ? In([folder], name) : null;
    }

    private static string? ReadGitFolder()
    {
        try
        {
            return new[] { Registry.CurrentUser, Registry.LocalMachine }.Select(root =>
            {
                using var key = root.OpenSubKey(@"Software\GitForWindows");
                return key?.GetValue("InstallPath") as string;
            }).FirstOrDefault(f => !string.IsNullOrEmpty(f));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    public Task<string?> OpenPowerShell(ConsolePrograms programs, string folder) => Start(() => PreparePowerShell(programs, folder));

    public Task<string?> StartClaudeCode(ConsolePrograms programs, string folder) => Start(() => PrepareClaudeCode(programs, folder));

    public Task<string?> StartClaudeSession(ConsolePrograms programs, string folder) => Start(() => PrepareNewSession(programs, folder));

    public Task<string?> OpenClaudeSession(ConsolePrograms programs, string folder, string id) => Start(() => PrepareSession(programs, folder, id));

    public Task<string?> Run(ConsolePrograms programs, string script) => Start(() => PrepareScript(programs, script));

    internal ProcessStartInfo PreparePowerShell(ConsolePrograms programs, string folder) => PowerShell(programs, folder, GoToFolder);

    internal ProcessStartInfo PrepareClaudeCode(ConsolePrograms programs, string folder) =>
        ClaudeCode(programs, folder, $"{GoToFolder}; & $env:{Program}");

    internal ProcessStartInfo PrepareNewSession(ConsolePrograms programs, string folder)
    {
        var start = ClaudeCode(programs, folder, StartSession);
        var settings = sessionSettings ?? throw new InvalidOperationException("There are no settings for sessions.");
        settings.Write();
        start.Environment[Settings] = settings.FilePath;
        return start;
    }

    internal ProcessStartInfo PrepareSession(ConsolePrograms programs, string folder, string id)
    {
        var start = ClaudeCode(programs, folder, $"{GoToFolder}; & $env:{Program} attach $env:{Session}");
        start.Environment[Session] = id;
        return start;
    }

    private ProcessStartInfo ClaudeCode(ConsolePrograms programs, string folder, string command)
    {
        var start = PowerShell(programs, folder, command);
        start.Environment[Program] = programs.ClaudeCode ?? throw new FileNotFoundException("Claude Code is not installed.");
        return start;
    }

    internal ProcessStartInfo PrepareScript(ConsolePrograms programs, string script)
    {
        var folder = Path.GetDirectoryName(script)!;
        ProcessStartInfo start;
        switch (Path.GetExtension(script).ToLowerInvariant())
        {
            case ".ps1":
                start = PowerShell(programs, folder, $"{GoToFolder}; & $env:{Script}");
                break;
            case ".py" when programs.Python is { } python:
                start = PowerShell(programs, folder, $"{GoToFolder}; & $env:{Program} $env:{Script}");
                start.Environment[Program] = python;
                break;
            case ".sh" when programs.GitBash is { } bash:
                // Git's bash would take quotes in an argument for its own.
                start = PowerShell(programs, folder, $"{GoToFolder}; & $env:{Program} -c 'eval ${Command}'");
                start.Environment[Program] = bash;
                start.Environment[Command] = $"exec bash \"$(cygpath -u \"${Script}\")\"";
                break;
            case ".bat" or ".cmd":
                start = Batch(folder);
                break;
            default:
                throw new NotSupportedException("No installed program can run this file.");
        }

        if (!File.Exists(script))
            throw new FileNotFoundException("The file no longer exists.");
        start.Environment[Script] = script;
        return start;
    }

    /// <summary>
    /// The Command Prompt replaces variables once in each command line. The outer one puts in the inner command, and only the
    /// inner one the path, so a percent sign in a path stays as it is. A script that ends with "exit" ends only the inner one.
    /// </summary>
    private ProcessStartInfo Batch(string folder)
    {
        // A network share cannot be its current folder. "pushd" gives it a drive letter for the time of the script.
        var isShare = folder.StartsWith(@"\\", StringComparison.Ordinal);
        var prompt = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var start = Prepare(prompt, folder);
        start.Arguments = $"/s /k \"\"{prompt}\" %{Command}%\"";
        start.WorkingDirectory = isShare ? Environment.SystemDirectory : folder;
        start.Environment[Command] = isShare
            ? $"/s /c \"pushd \"%{Folder}%\" && \"%{Script}%\" & popd\""
            : $"/s /c \"\"%{Script}%\"\"";
        return start;
    }

    /// <summary>A window that stays open after the command. The execution policy of the user applies.</summary>
    private ProcessStartInfo PowerShell(ConsolePrograms programs, string folder, string command)
    {
        var start = Prepare(programs.PowerShell, folder);
        foreach (var argument in new[] { "-NoExit", "-Command", command })
            start.ArgumentList.Add(argument);
        return start;
    }

    private ProcessStartInfo Prepare(string program, string folder)
    {
        if (!Directory.Exists(folder))
            throw new DirectoryNotFoundException("The folder no longer exists.");
        var start = new ProcessStartInfo(program) { WorkingDirectory = Environment.SystemDirectory };
        start.Environment.Clear();
        foreach (var (name, value) in readEnvironment())
            start.Environment[name] = value;
        start.Environment[Folder] = folder;
        return start;
    }

    private static Task<string?> Start(Func<ProcessStartInfo> prepare) => Task.Run(() =>
    {
        try
        {
            Process.Start(prepare())?.Dispose();
            return null;
        }
        catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
            return e is Win32Exception { NativeErrorCode: > 0 and var code } ? new Win32Exception(code).Message : e.Message;
        }
    });

    public Task<bool> IsDownloaded(string path) => Task.Run(() => IsMarked(() => File.ReadAllText(path + ":Zone.Identifier")));

    /// <param name="read">Reads the mark of a file.</param>
    internal static bool IsMarked(Func<string> read)
    {
        const int invalidName = unchecked((int)0x8007007B);
        try
        {
            return ZonePattern().Match(read()) is not { Success: true } zone || !int.TryParse(zone.Groups[1].ValueSpan, out var id) || id >= 3;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException || e.HResult == invalidName)
        {
            // There is no mark, or the drive cannot store one.
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    [GeneratedRegex(@"^\s*ZoneId\s*=\s*(\d+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex ZonePattern();
}
