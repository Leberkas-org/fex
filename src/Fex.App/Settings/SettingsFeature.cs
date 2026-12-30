using Fex.Core.Settings;

namespace Fex.App.Settings;

/// <summary>What the settings page needs.</summary>
/// <param name="ExplorerKey">Null if this copy is not installed and so cannot have the shortcut.</param>
/// <param name="HasJumpList">False if this copy must not change the menu of the taskbar icon.</param>
public sealed record SettingsFeature(SettingsStore Store, IExplorerKey? ExplorerKey, bool HasJumpList);
