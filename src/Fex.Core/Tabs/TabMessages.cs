using Fex.Core.Folders;
using Fex.Core.Locations;

namespace Fex.Core.Tabs;

/// <summary>What the user had selected and where they had scrolled to, restored when going back.</summary>
public sealed record TabViewState(IReadOnlyList<string> Selected, string? Focused, double ScrollOffset)
{
    public static TabViewState Empty { get; } = new([], null, 0);

    public static TabViewState Select(string name) => new([name], name, 0);
}

/// <summary>Sent by a tab's view model to its actor.</summary>
public abstract record TabCommand
{
    /// <param name="Leaving">View state of the current location, kept in the history.</param>
    public sealed record Navigate(Location Target, TabViewState Leaving) : TabCommand;

    public sealed record GoBack(TabViewState Leaving) : TabCommand;

    public sealed record GoForward(TabViewState Leaving) : TabCommand;

    public sealed record GoUp(TabViewState Leaving) : TabCommand;

    public sealed record Refresh : TabCommand;

    /// <summary>Gives up a pending navigation, or stops reading the current folder.</summary>
    public sealed record Cancel : TabCommand;

    public sealed record Arrange(Arrangement Arrangement) : TabCommand;
}

/// <summary>Published by a tab's actor. Immutable, and delivered in order.</summary>
public abstract record TabEvent
{
    /// <param name="Pending">Location being opened, or null while the current one is read.</param>
    public sealed record Loading(Location? Pending) : TabEvent;

    public sealed record Idle : TabEvent;

    /// <summary>The tab now shows another location. Its items follow in <see cref="Items"/>.</summary>
    public sealed record Navigated(
        Location Location, bool CanGoBack, bool CanGoForward, TabViewState Restore, FolderSort Sort) : TabEvent;

    /// <param name="Shown">Sorted and filtered.</param>
    /// <param name="Renamed">Old to new names since the last event, so that the selection can follow.</param>
    /// <param name="IsComplete">False while the folder is still being read.</param>
    public sealed record Items(
        IReadOnlyList<FolderItem> Shown, IReadOnlyDictionary<string, string> Renamed, bool IsComplete) : TabEvent;

    /// <summary>The tab stays where it was.</summary>
    public sealed record Failed(Location Location, string Message) : TabEvent;
}
