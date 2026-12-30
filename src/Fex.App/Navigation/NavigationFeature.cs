using Fex.Core.Navigation;

namespace Fex.App.Navigation;

/// <summary>What windows need for the address bar and the navigation pane.</summary>
/// <param name="Defaults">Folders Quick access starts with.</param>
public sealed record NavigationFeature(SubfolderReader Subfolders, DefaultPins Defaults);
