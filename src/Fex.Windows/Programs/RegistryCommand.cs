namespace Fex.Windows.Programs;

internal static class RegistryCommand
{
    /// <summary>The program of a command such as <c>"C:\...\Code.exe" "%1"</c>.</summary>
    public static string? ProgramOf(string? command)
    {
        command = command?.Trim();
        if (string.IsNullOrEmpty(command))
            return null;
        if (command[0] == '"')
            return command.IndexOf('"', 1) is > 0 and var end ? command[1..end] : null;
        var extension = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return extension < 0 ? null : command[..(extension + 4)];
    }
}
