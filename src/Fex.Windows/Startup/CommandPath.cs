using Fex.Windows.Interop;
using Microsoft.Win32;

namespace Fex.Windows.Startup;

/// <summary>Lets terminals find the app by its name, through the search path of the current user.</summary>
/// <param name="folder">Where the program lies.</param>
/// <param name="environment">The key with the variables of the user. Tests use one of their own.</param>
public sealed class CommandPath(string folder, string environment)
{
    private const string Name = "Path";
    private const string RealEnvironment = "Environment";

    /// <summary>For the running program.</summary>
    public CommandPath()
        : this(Path.GetDirectoryName(Environment.ProcessPath)!, RealEnvironment)
    {
    }

    public void Add() => Change(entries => entries.Any(IsFolder) ? entries : [.. entries, folder]);

    public void Remove() => Change(entries => [.. entries.Where(e => !IsFolder(e))]);

    private bool IsFolder(string entry) => string.Equals(
        Environment.ExpandEnvironmentVariables(entry.Trim().Trim('"')).TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    private void Change(Func<string[], string[]> change)
    {
        using var key = Registry.CurrentUser.CreateSubKey(environment);

        // Variables in it, such as %USERPROFILE%, have to stay as they are.
        var value = key.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value is not (null or string))
            return;
        var old = (string?)value ?? "";
        string[] entries = old.Length == 0 ? [] : old.Split(';');

        // An empty entry at the end only comes from a semicolon there.
        if (entries is [.., ""])
            entries = entries[..^1];
        var changed = change(entries);
        if (changed.SequenceEqual(entries))
            return;
        if (changed.Length == 0)
            key.DeleteValue(Name);
        else
            key.SetValue(Name, string.Join(';', changed), value is null ? RegistryValueKind.ExpandString : key.GetValueKind(Name));

        // Otherwise new terminals only know it after the next sign-in.
        if (environment == RealEnvironment)
            Native.SendMessageTimeoutW(Native.AllWindows, Native.SettingChange, 0, RealEnvironment, Native.AbortIfHung, 200, out _);
    }
}
