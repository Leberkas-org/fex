using Fex.Core.Navigation;

namespace Fex.Core.JumpList;

/// <summary>Decides what the menu shows.</summary>
/// <param name="removed">Paths the user has removed from the menu since it was last written. They must not be shown.</param>
/// <param name="slots">How many entries Windows shows.</param>
public delegate IReadOnlyList<FolderLocation> ChooseFolders(IReadOnlyList<string> removed, int slots);

/// <summary>The menu that appears on a right-click on the taskbar icon of the app.</summary>
public interface IJumpList
{
    /// <summary>
    /// Replaces the menu in the background, one call after the other. A failure keeps the old menu and is not reported:
    /// the task always succeeds.
    /// </summary>
    /// <param name="choose">Called on another thread. Not called if Windows does not accept a new menu.</param>
    Task Update(ChooseFolders choose);
}
