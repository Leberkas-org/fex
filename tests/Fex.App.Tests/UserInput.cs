using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Fex.App.Windows;

namespace Fex.App.Tests;

/// <summary>Keyboard and mouse input through the window, as a user would give it.</summary>
internal static class UserInput
{
    public static void Press(this ExplorerWindow window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
    }

    public static void Type(this ExplorerWindow window, string text)
    {
        window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    public static Point PointOf(this ExplorerWindow window, string item)
    {
        var index = window.Tabs.Active!.Selection.IndexOf(item);
        Assert.True(index >= 0, $"{item} is not shown");
        var bounds = window.List.BoundsOf(index);

        // On the name in every view, and on the icon in icon views.
        return window.List.TranslatePoint(new Point(bounds.X + Math.Min(50, bounds.Width / 2), bounds.Center.Y), window)!.Value;
    }

    public static void Click(this Window window, Point point, RawInputModifiers modifiers = RawInputModifiers.None, MouseButton button = MouseButton.Left)
    {
        window.MouseMove(point, modifiers);
        window.MouseDown(point, button, modifiers);
        window.MouseUp(point, button, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    public static void Click(this ExplorerWindow window, string item, RawInputModifiers modifiers = RawInputModifiers.None, MouseButton button = MouseButton.Left) =>
        window.Click(window.PointOf(item), modifiers, button);

    public static void Drag(this Window window, Point from, Point to, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.MouseMove(from, modifiers);
        window.MouseDown(from, MouseButton.Left, modifiers);
        var held = modifiers | RawInputModifiers.LeftMouseButton;
        window.MouseMove(from + (to - from) / 2, held);
        window.MouseMove(to, held);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(to, MouseButton.Left, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    public static Point CenterOf(this Window window, Control control) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    public static string Selected(this ExplorerWindow window) =>
        string.Join(' ', window.Tabs.Active!.Selection.Selected.Select(i => i.Name));

    public static string Shown(this ExplorerWindow window) =>
        string.Join(' ', window.Tabs.Active!.Items.Select(i => i.Name));
}
