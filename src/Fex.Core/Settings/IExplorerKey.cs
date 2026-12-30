namespace Fex.Core.Settings;

/// <summary>Which program Windows+E opens.</summary>
public enum ExplorerKeyOwner
{
    /// <summary>Windows Explorer, unless something unknown has changed it.</summary>
    Windows,
    App,
    Other,
}

/// <param name="Program">File name of another program that has the shortcut.</param>
public sealed record ExplorerKeyState(ExplorerKeyOwner Owner, string? Program = null);

/// <summary>Lets Windows+E open this app, for the current user. Both methods use the registry.</summary>
public interface IExplorerKey
{
    ExplorerKeyState Read();

    /// <summary>Takes the shortcut, or returns it to Windows if this app has it.</summary>
    /// <returns>An error message, or null.</returns>
    string? Set(bool isOn);
}
