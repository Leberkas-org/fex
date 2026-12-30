using Fex.Core.Navigation;

namespace Fex.Core.Sessions;

/// <summary>Where a window is while it is neither maximized, minimized nor full-screen.</summary>
/// <param name="X">In physical pixels of the screen, like <paramref name="Y"/>.</param>
/// <param name="Width">Independent of the display's scaling, like <paramref name="Height"/>.</param>
public sealed record WindowPlacement(int X, int Y, double Width, double Height, bool IsMaximized);

/// <summary>A window as it is remembered. It has at least one tab.</summary>
public sealed record SessionWindow(IReadOnlyList<Location> Tabs, int ActiveTab, WindowPlacement Placement);

/// <summary>The file. Windows are ordered from front to back.</summary>
public sealed record SavedSession
{
    public IReadOnlyList<SavedWindow> Windows { get; init; } = [];
}

public sealed record SavedWindow
{
    public IReadOnlyList<string> Tabs { get; init; } = [];
    public int ActiveTab { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }
    public bool IsMaximized { get; init; }

    internal static SavedWindow From(SessionWindow window) => new()
    {
        Tabs = [.. window.Tabs.Select(t => t.Address)],
        ActiveTab = window.ActiveTab,
        X = window.Placement.X,
        Y = window.Placement.Y,
        Width = window.Placement.Width,
        Height = window.Placement.Height,
        IsMaximized = window.Placement.IsMaximized,
    };

    /// <summary>Null if no tab is left after skipping unknown addresses.</summary>
    internal SessionWindow? Parse()
    {
        // A file changed by hand can contain null anywhere.
        var tabs = new List<Location>();
        var active = 0;
        foreach (var (index, address) in (Tabs ?? []).Index())
        {
            if (address is null || !LocationParser.TryParse(address, out var location, out _))
                continue;
            if (index <= ActiveTab)
                active = tabs.Count;
            tabs.Add(location);
        }

        return tabs.Count == 0 ? null : new SessionWindow(tabs, active, new WindowPlacement(X, Y, Width, Height, IsMaximized));
    }
}
