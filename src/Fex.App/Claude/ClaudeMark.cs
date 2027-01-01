using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Fex.App.Appearance;
using Fex.Core.Claude;

namespace Fex.App.Claude;

/// <summary>Shows the state of a session. Each state has its own shape, so the color is not needed to tell them apart.</summary>
internal sealed class ClaudeMark : Control
{
    private static readonly Geometry Bubble = Geometry.Parse("M2,2.5 H14 V11 H8 L4.5,14 V11 H2 Z");
    private static readonly Geometry Arc = Geometry.Parse("M8,2 A6,6 0 1 1 2,8");
    private static readonly Geometry Check = Geometry.Parse("M2.5,8.5 L6,12 L13.5,4");
    private static readonly Geometry Ring = Geometry.Parse("M3.5,8 A4.5,4.5 0 1 1 12.5,8 A4.5,4.5 0 1 1 3.5,8");
    private static readonly Geometry Dash = Geometry.Parse("M4,8 H12");

    private ClaudeState? _state;

    public ClaudeMark()
    {
        Width = Height = 14;
        IsHitTestVisible = false;
        IsVisible = false;
    }

    /// <summary>Null hides it.</summary>
    public ClaudeState? State
    {
        get => _state;
        set
        {
            if (_state == value)
                return;
            _state = value;
            IsVisible = value is not null;
            InvalidateVisual();
        }
    }

    /// <summary>In a square of 16.</summary>
    public static Geometry ShapeOf(ClaudeState state) => state switch
    {
        ClaudeState.NeedsUser => Bubble,
        ClaudeState.Working => Arc,
        ClaudeState.Finished => Check,
        ClaudeState.Ready => Ring,
        _ => Dash,
    };

    public static string NameOf(ClaudeState state) => state switch
    {
        ClaudeState.NeedsUser => "Needs you",
        ClaudeState.Working => "Working",
        ClaudeState.Finished => "Finished",
        ClaudeState.Ready => "Ready for your next message",
        _ => "Not running",
    };

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Palette.Current.Changed += InvalidateVisual;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Palette.Current.Changed -= InvalidateVisual;
    }

    public override void Render(DrawingContext context)
    {
        if (_state is not { } state)
            return;
        var palette = Palette.Current;
        var brush = state switch
        {
            ClaudeState.NeedsUser or ClaudeState.Working => palette.Claude,
            ClaudeState.Finished => palette.Finished,
            _ => palette.SecondaryText,
        };
        var turn = state == ClaudeState.Working ? Turning.Next(this) : Matrix.Identity;
        using (context.PushTransform(turn * Matrix.CreateScale(Bounds.Width / 16, Bounds.Height / 16)))
            context.DrawGeometry(state == ClaudeState.NeedsUser ? brush : null, new Pen(brush, 1.8, null, PenLineCap.Round, PenLineJoin.Round), ShapeOf(state));
    }
}
