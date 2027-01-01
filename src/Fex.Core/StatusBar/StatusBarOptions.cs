using System.Text.Json.Serialization;

namespace Fex.Core.StatusBar;

public enum StatusBarStyle
{
    Colorful,
    Subtle,
}

public enum BranchPlace
{
    StatusBar,
    CommandBar,
    Both,
}

/// <summary>What the user has chosen for the status bar. The other options keep their values while Powerline is off.</summary>
public sealed record StatusBarOptions
{
    /// <summary>Shows segments. Off, everything looks and works as if there were no segments.</summary>
    public bool IsPowerline { get; init; } = true;

    public StatusBarStyle Style { get; init; }

    public BranchPlace BranchPlace { get; init; }

    /// <summary>Fetch, Pull and Push in the command bar.</summary>
    public bool HasRemoteButtons { get; init; } = true;

    public bool ShowSelection { get; init; } = true;

    /// <summary>Commits ahead and behind.</summary>
    public bool ShowSync { get; init; } = true;

    /// <summary>Changes and conflicts.</summary>
    public bool ShowChanges { get; init; } = true;

    public bool ShowOperation { get; init; } = true;

    public bool ShowProgress { get; init; } = true;

    public bool ShowFreeSpace { get; init; } = true;

    /// <summary>Of Claude Code. The list of them stays in the command bar.</summary>
    public bool ShowSessions { get; init; } = true;

    // What is in effect. Nobody else has to know that Powerline decides over the other options.

    [JsonIgnore]
    public bool IsBranchInCommandBar => !IsPowerline || BranchPlace != BranchPlace.StatusBar;

    [JsonIgnore]
    public bool AreRemotesInCommandBar => !IsPowerline || HasRemoteButtons;

    /// <summary>The changes are needed even if nothing else shows them.</summary>
    [JsonIgnore]
    public bool NeedsChanges => IsPowerline && ShowChanges;

    [JsonIgnore]
    public bool NeedsFreeSpace => IsPowerline && ShowFreeSpace;

    /// <summary>Running commands are shown here instead of above the files.</summary>
    [JsonIgnore]
    public bool TakesProgress => IsPowerline && ShowProgress;
}
