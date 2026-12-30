using Fex.Core.Navigation;

namespace Fex.Core.ContextMenu;

/// <summary>Commands from the Windows menu that the app carries out itself.</summary>
public enum ShellMenuCommand
{
    /// <summary>The menu was closed, or Windows runs the command.</summary>
    None,
    Open,
    Rename,
    Cut,
    Copy,
    Paste,
    Delete,

    /// <summary>An item was created from the New submenu.</summary>
    New,

    /// <summary>The app's own entry for Quick access was chosen.</summary>
    Pin,
}

/// <summary>The app's own entry for Quick access, which replaces the one that changes Windows Explorer's pins.</summary>
public enum PinEntry
{
    None,
    Pin,
    Unpin,
}

/// <param name="At">In physical pixels of the screen. At the pointer if null.</param>
/// <param name="StillWanted">Asked before the menu appears, because the user may do something else while it is built.</param>
public sealed record MenuRequest(nint Window, bool Extended, PinEntry Pin, (int X, int Y)? At, Func<bool> StillWanted);

/// <summary>
/// The classic menu. The app stays usable while Windows builds it. If an installed program does not respond in time, a
/// menu with the app's own commands appears instead.
/// </summary>
public interface IShellMenu
{
    /// <summary>Completes when the menu is closed. Commands of Windows may still be running then.</summary>
    /// <exception cref="TimeoutException">An installed program stopped responding after the menu was shown.</exception>
    Task<ShellMenuCommand> ShowForItems(IReadOnlyList<string> paths, MenuRequest request);

    Task<ShellMenuCommand> ShowForBackground(FolderLocation folder, MenuRequest request);

    /// <summary>Makes the first menu appear faster.</summary>
    Task Prepare();
}
