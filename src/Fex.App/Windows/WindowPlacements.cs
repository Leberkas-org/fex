using Avalonia;
using Avalonia.Controls;
using Fex.App.Tabs;
using Fex.Core.Settings;

namespace Fex.App.Windows;

/// <param name="WorkingArea">Without the taskbar, in physical pixels.</param>
internal readonly record struct Display(PixelRect WorkingArea, double Scaling);

internal static class WindowPlacements
{
    /// <summary>How much of the title bar must be visible to move the window, independent of scaling.</summary>
    private const double Grip = 100;

    /// <summary>
    /// Leaves a window where it was if the user can still reach its title bar. Otherwise it moves into the nearest
    /// display, and becomes smaller if it does not fit.
    /// </summary>
    public static WindowPlacement Fit(WindowPlacement placement, IReadOnlyList<Display> displays, Size minimum)
    {
        placement = placement with
        {
            Width = Math.Max(placement.Width, minimum.Width),
            Height = Math.Max(placement.Height, minimum.Height),
        };
        if (displays.Count == 0 || displays.Any(d => CanReach(placement, d)))
            return placement;

        var (area, scaling) = displays.MinBy(d => Distance(placement, d));
        var width = Math.Min(placement.Width, area.Width / scaling);
        var height = Math.Min(placement.Height, area.Height / scaling);
        return placement with
        {
            X = Math.Clamp(placement.X, area.X, area.Right - (int)(width * scaling)),
            Y = Math.Clamp(placement.Y, area.Y, area.Bottom - (int)(height * scaling)),
            Width = width,
            Height = height,
        };
    }

    private static bool CanReach(WindowPlacement placement, Display display)
    {
        // Half of the bar's height is enough to grab it. Windows itself places windows a few pixels outside.
        var (area, scaling) = display;
        var width = Math.Min(area.Right, (long)placement.X + (long)(placement.Width * scaling)) - Math.Max(area.X, placement.X);
        var bar = (int)(TabStrip.StripHeight * scaling);
        var height = Math.Min(area.Bottom, (long)placement.Y + bar) - Math.Max(area.Y, placement.Y);
        return width >= Grip * scaling && height >= bar / 2;
    }

    private static double Distance(WindowPlacement placement, Display display)
    {
        var (area, scaling) = display;
        var x = placement.X + placement.Width * scaling / 2;
        var y = placement.Y + placement.Height * scaling / 2;
        var (dx, dy) = (x - Math.Clamp(x, area.X, area.Right), y - Math.Clamp(y, area.Y, area.Bottom));
        return dx * dx + dy * dy;
    }

    public static IReadOnlyList<Display> DisplaysOf(Window window) =>
        [.. window.Screens.All.Select(s => new Display(s.WorkingArea, s.Scaling))];
}
