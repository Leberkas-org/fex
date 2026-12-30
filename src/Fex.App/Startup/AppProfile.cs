using Fex.Core.JumpList;
using Fex.Windows.JumpList;
using Velopack.Locators;

namespace Fex.App.Startup;

/// <summary>Which copy of the app this is. Copies with different names share neither settings nor windows.</summary>
/// <param name="test">Names a separate copy for testing. Empty for the normal one.</param>
public sealed class AppProfile(string? test)
{
    public bool IsTest { get; } = !string.IsNullOrEmpty(test);

    /// <summary>Whether setup has installed this copy. Only such a copy may take shortcuts of Windows.</summary>
    public bool IsInstalled(IVelopackLocator locator) => !IsTest && locator.CurrentlyInstalledVersion is not null;

    /// <summary>The menu of the taskbar icon, which every copy has for itself. Null for one for testing.</summary>
    public IJumpList? JumpList(IVelopackLocator locator) => IsTest ? null : new TaskbarJumpList(locator.AppUserModelId);

    public string Name { get; } = string.IsNullOrEmpty(test) ? "fex" : $"fex-{test}";

    /// <summary>
    /// Everything the app remembers. Not in the local folder of the same name: that is where setup installs the app, and
    /// it is emptied by setup and uninstalling.
    /// </summary>
    public string DataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Name);
}
