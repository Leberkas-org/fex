namespace Fex.Core.Programs;

/// <summary>Paths of the installed programs that run in a terminal window. Null if one is not installed.</summary>
/// <param name="PowerShell">Part of Windows, so there is always one.</param>
public sealed record ConsolePrograms(string PowerShell, string? ClaudeCode = null, string? Python = null, string? GitBash = null)
{
    /// <summary>What runs a script, as shown to the user. Null if the file is no script or its program is not installed.</summary>
    public string? RunnerOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".ps1" => "PowerShell",
        ".bat" or ".cmd" => "Command Prompt",
        ".py" when Python is not null => "Python",
        ".sh" when GitBash is not null => "Git Bash",
        _ => null,
    };
}

/// <summary>
/// Opens terminal windows. They keep running when this app ends. The methods that open one return an error message, or null.
/// </summary>
public interface ITerminal
{
    /// <summary>Reads the registry and the disk.</summary>
    ConsolePrograms Find();

    Task<string?> OpenPowerShell(ConsolePrograms programs, string folder);

    /// <summary>Starts a new session that ends with its window, with a PowerShell prompt after it.</summary>
    Task<string?> StartClaudeCode(ConsolePrograms programs, string folder);

    /// <summary>Starts a new session that keeps running without its window, and shows it.</summary>
    Task<string?> StartClaudeSession(ConsolePrograms programs, string folder);

    /// <summary>Shows a session that runs in the background, or starts it again.</summary>
    Task<string?> OpenClaudeSession(ConsolePrograms programs, string folder, string id);

    /// <summary>Runs a script in its own folder. Its window stays open.</summary>
    Task<string?> Run(ConsolePrograms programs, string script);

    /// <summary>Whether Windows has marked a file as coming from the internet. Also true if that is not certain.</summary>
    Task<bool> IsDownloaded(string path);
}
