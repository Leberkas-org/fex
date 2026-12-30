using Fex.Core.StatusBar;

namespace Fex.App.StatusBar;

/// <summary>What windows need for their status bar.</summary>
public sealed record StatusBarFeature(ReadDriveSpace ReadSpace, TimeProvider Time);
