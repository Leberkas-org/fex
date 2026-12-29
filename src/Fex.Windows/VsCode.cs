using System.ComponentModel;
using System.Diagnostics;
using Fex.Core.Shell;
using Microsoft.Win32;

namespace Fex.Windows;

/// <param name="readDefault">The default value of a key below HKEY_CURRENT_USER or HKEY_LOCAL_MACHINE.</param>
/// <param name="programFolders">Where programs are installed, for the current user and for all users.</param>
public sealed class VsCode(Func<RegistryHive, string, string?> readDefault, IReadOnlyList<string> programFolders) : IExternalEditor
{
    private const string AppPath = @"Software\Microsoft\Windows\CurrentVersion\App Paths\Code.exe";
    private const string OpenCommand = @"Software\Classes\Applications\Code.exe\shell\open\command";

    public VsCode()
        : this(ReadRegistry,
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        ])
    {
    }

    public string? Find()
    {
        RegistryHive[] hives = [RegistryHive.CurrentUser, RegistryHive.LocalMachine];
        return hives.Select(h => readDefault(h, AppPath)?.Trim().Trim('"'))
            .Concat(hives.Select(h => ProgramOf(readDefault(h, OpenCommand))))
            .Concat(programFolders.Select(f => Path.Combine(f, "Microsoft VS Code", "Code.exe")))
            .FirstOrDefault(p => p is not null && Path.IsPathFullyQualified(p) && File.Exists(p));
    }

    /// <summary>The program of a command such as <c>"C:\...\Code.exe" "%1"</c>.</summary>
    private static string? ProgramOf(string? command)
    {
        command = command?.Trim();
        if (string.IsNullOrEmpty(command))
            return null;
        if (command[0] == '"')
            return command.IndexOf('"', 1) is > 0 and var end ? command[1..end] : null;
        var extension = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return extension < 0 ? null : command[..(extension + 4)];
    }

    private static string? ReadRegistry(RegistryHive hive, string key)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var opened = root.OpenSubKey(key);
            return opened?.GetValue(null) as string;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    public Task<string?> Open(string program, string folder) => Task.Run(() =>
    {
        var start = new ProcessStartInfo(program)
        {
            ArgumentList = { folder },
            // Windows locks the working directory of a program. The opened folder must stay free to be renamed.
            WorkingDirectory = Path.GetDirectoryName(program),
            CreateNoWindow = true,
        };

        // Set in the terminal of VS Code. With the first one, Code.exe would run as Node.js, without a window.
        foreach (var name in start.Environment.Keys.ToList())
        {
            if (name.Equals("ELECTRON_RUN_AS_NODE", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("VSCODE_", StringComparison.OrdinalIgnoreCase))
                start.Environment.Remove(name);
        }

        try
        {
            Process.Start(start)?.Dispose();
            return null;
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            return e is Win32Exception { NativeErrorCode: var code } ? new Win32Exception(code).Message : e.Message;
        }
    });
}
