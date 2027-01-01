using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Fex.App.Appearance;

namespace Fex.App.Claude;

/// <summary>
/// Turns the marks of working sessions, all at the same angle. Sessions work for hours, so it draws less often than the
/// screen and only while the app is in use. Otherwise nobody looks for the states either, and a turning mark could be wrong.
/// </summary>
internal static class Turning
{
    private const int Round = 1600;
    private static readonly HashSet<Control> Waiting = [];
    private static readonly DispatcherTimer Timer = new(TimeSpan.FromMilliseconds(40), DispatcherPriority.Background, (_, _) => Draw());
    private static bool _isActive;

    static Turning() => Timer.Stop();

    /// <summary>A window of the app is active.</summary>
    public static bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value)
                return;
            _isActive = value;
            if (value)
                Draw();
            else
                Timer.Stop();
        }
    }

    internal static bool IsRunning => Timer.IsEnabled;

    /// <summary>For a shape in a square of 16. Called while drawing, and draws the control again after a moment.</summary>
    public static Matrix Next(Control control)
    {
        if (!Motion.IsWanted)
            return Matrix.Identity;
        Waiting.Add(control);
        if (_isActive)
            Timer.Start();
        return Matrix.CreateTranslation(-8, -8) * Matrix.CreateRotation(Environment.TickCount64 % Round * Math.Tau / Round) * Matrix.CreateTranslation(8, 8);
    }

    private static void Draw()
    {
        // Those that are still there and at work ask again while they are drawn.
        Timer.Stop();
        var controls = Waiting.ToList();
        Waiting.Clear();
        foreach (var control in controls)
            control.InvalidateVisual();
    }
}
