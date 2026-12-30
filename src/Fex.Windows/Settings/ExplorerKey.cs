using System.Security;
using Fex.Core.Settings;
using Fex.Windows.Programs;
using Microsoft.Win32;

namespace Fex.Windows.Settings;

/// <summary>
/// Windows+E opens a shell class whose handler can be replaced for the current user. Microsoft does not document it.
/// </summary>
/// <param name="program">What Windows+E is to open.</param>
/// <param name="classes">Where the classes of the current user are. Tests use a key of their own.</param>
public sealed class ExplorerKey(string program, string classes) : IExplorerKey
{
    private const string Class = "{52205fd8-5dfb-447d-801a-d0b52f2e83e1}";
    private const string Handler = "DelegateExecute";

    /// <summary>The keys from the class down to the command.</summary>
    private readonly string[] _keys =
    [
        $@"{classes}\{Class}",
        $@"{classes}\{Class}\shell",
        $@"{classes}\{Class}\shell\OpenNewWindow",
        $@"{classes}\{Class}\shell\OpenNewWindow\command",
    ];

    /// <summary>For the running program.</summary>
    public ExplorerKey()
        : this(Environment.ProcessPath!, @"Software\Classes\CLSID")
    {
    }

    public ExplorerKeyState Read()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(_keys[^1]);

            // Windows adds the values for all users to those of this one. Only an empty handler hides Explorer's own.
            if (key?.GetValue(Handler) is not "" || key.GetValue(null) is not string { Length: > 0 } command)
                return new(ExplorerKeyOwner.Windows);
            var target = RegistryCommand.ProgramOf(command) ?? command;
            return string.Equals(target, program, StringComparison.OrdinalIgnoreCase)
                ? new(ExplorerKeyOwner.App)
                : new(ExplorerKeyOwner.Other, Path.GetFileName(target));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            return new(ExplorerKeyOwner.Windows);
        }
    }

    public string? Set(bool isOn)
    {
        try
        {
            if (isOn)
                Take();
            else if (Read().Owner == ExplorerKeyOwner.App)
                Return();
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            return e.Message;
        }
    }

    private void Take()
    {
        using var key = Registry.CurrentUser.CreateSubKey(_keys[^1]);
        key.SetValue(null, $"\"{program}\"");

        // Comes last, because it is what makes the command count.
        key.SetValue(Handler, "");
    }

    private void Return()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_keys[^1], throwOnMissingSubKey: false);
        foreach (var name in _keys.Reverse().Skip(1))
        {
            using (var key = Registry.CurrentUser.OpenSubKey(name))
            {
                if (key is null || key.SubKeyCount > 0 || key.ValueCount > 0)
                    return;
            }

            Registry.CurrentUser.DeleteSubKey(name, throwOnMissingSubKey: false);
        }
    }
}
