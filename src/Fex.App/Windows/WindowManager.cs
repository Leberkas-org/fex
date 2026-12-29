using Avalonia;
using Avalonia.Controls;
using Fex.App.Services;
using Fex.App.Tabs;
using Fex.Core.Locations;
using Fex.Core.Settings;

namespace Fex.App.Windows;

/// <summary>All open windows, the most recently used one first.</summary>
public sealed class WindowManager(AppServices services)
{
    private readonly List<ExplorerWindow> _windows = [];

    public IReadOnlyList<ExplorerWindow> All => _windows;

    /// <summary>
    /// The real pointer position. Positions in pointer events are relative to a window that moves during a tab drag.
    /// Null in tests.
    /// </summary>
    public Func<PixelPoint>? PointerPosition { get; set; }

    public event Action? LastClosed;

    /// <summary>What a start of the app does, whether it is the first one or not.</summary>
    /// <returns>The window in front.</returns>
    public ExplorerWindow Launch(IReadOnlyList<string> arguments)
    {
        var isStart = _windows.Count == 0;
        if (isStart)
            Restore(activate: arguments.Count == 0);
        if (isStart && arguments.Count == 0 && _windows.Count > 0)
            return _windows[0];

        Location location = Location.ThisPc;
        string? error = null;
        if (arguments.Count > 0 && LocationParser.TryParse(arguments[0], out var given, out error))
            location = given;
        var window = Open(location);
        if (error is not null)
            window.Tabs.Active?.ShowError(error);
        return window;
    }

    /// <summary>Shows a problem that belongs to no particular window in the one that is used.</summary>
    internal void ShowError(string message) =>
        (_windows.FirstOrDefault(w => w.IsActive) ?? _windows.FirstOrDefault())?.Tabs.Active?.ShowError(message);

    /// <summary>The open windows as they are remembered. Those without tabs are about to close.</summary>
    internal IReadOnlyList<SessionWindow> Capture() =>
    [
        .. _windows.Where(w => w.Tabs.Active is not null).Select(w => new SessionWindow(
            [.. w.Tabs.All.Select(t => t.Location)], w.Tabs.IndexOf(w.Tabs.Active!), w.Placement)),
    ];

    /// <param name="activate">Give the focus to the front window.</param>
    private void Restore(bool activate)
    {
        // From back to front, so that they end up in the same order.
        var remembered = services.Session.Resume();
        for (var i = remembered.Count - 1; i >= 0; i--)
        {
            var (tabs, active, placement) = remembered[i];
            var window = Create();
            window.ShowActivated = activate && i == 0;
            window.Place(placement);

            // The active tab goes first, because the first one in a window becomes active and opens its folder.
            window.Tabs.Add(services.OpenTab(tabs[active], isRestored: true));
            for (var j = 0; j < tabs.Count; j++)
            {
                if (j != active)
                    window.Tabs.Add(services.OpenTab(tabs[j], isRestored: true), j, activate: false);
            }

            window.Show();
        }
    }

    public ExplorerWindow Open(Location location)
    {
        var window = Create();
        window.Tabs.Add(services.OpenTab(location));
        if (_windows.Count > 1)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Position = _windows[1].Position + new PixelPoint(30, 30);
        }

        window.Show();
        return window;
    }

    /// <summary>A window for a tab that is being dragged. It does not take the focus until it is dropped.</summary>
    internal ExplorerWindow OpenFloating(TabViewModel tab, ExplorerWindow origin)
    {
        var window = Create();
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.ShowActivated = false;
        window.Position = origin.Position;
        if (origin.WindowState == WindowState.Normal)
        {
            window.Width = origin.Width;
            window.Height = origin.Height;
        }

        window.WindowState = WindowState.Normal;
        window.Tabs.Add(tab);
        window.Show();
        return window;
    }

    /// <summary>The window whose tab strip is visible at a point of the screen.</summary>
    internal ExplorerWindow? StripAt(PixelPoint point, ExplorerWindow except)
    {
        // Only the topmost window counts, or tabs would drop into strips hidden behind it.
        var top = _windows.FirstOrDefault(w =>
            w != except && w.IsVisible && w.WindowState != WindowState.Minimized && w.ScreenArea.Contains(point));
        return top is not null && top.StripArea.Contains(point) ? top : null;
    }

    private ExplorerWindow Create()
    {
        var window = new ExplorerWindow(services);
        _windows.Insert(0, window);
        window.Activated += (_, _) =>
        {
            if (_windows.Remove(window))
                _windows.Insert(0, window);
            services.Session.SaveSoon();
        };
        window.Tabs.Changed += services.Session.SaveSoon;
        window.Tabs.ActiveChanged += services.Session.SaveSoon;
        window.PlacementChanged += services.Session.SaveSoon;
        window.Closed += (_, _) =>
        {
            // The tabs of the last window come back with the next start. They are still there, unless the user closed them.
            if (_windows.Count == 1 && window.Tabs.Active is not null)
                services.Session.Freeze();
            _windows.Remove(window);
            services.Session.SaveSoon();
            if (_windows.Count == 0)
                LastClosed?.Invoke();
        };
        return window;
    }
}
