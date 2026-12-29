using Avalonia;
using Avalonia.Controls;
using Fex.App.Services;
using Fex.App.Tabs;
using Fex.Core.Locations;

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
        };
        window.Closed += (_, _) =>
        {
            _windows.Remove(window);
            if (_windows.Count == 0)
                LastClosed?.Invoke();
        };
        return window;
    }
}
