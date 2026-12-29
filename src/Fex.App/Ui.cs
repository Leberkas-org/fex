using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Fex.App.Services;
using Fex.Core.Folders;

namespace Fex.App;

/// <summary>Small building blocks shared by all parts of the window.</summary>
internal static class Ui
{
    public static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    /// <summary>Keeps a property set to one of the palette's brushes, also after a theme change.</summary>
    public static T Themed<T>(this T control, AvaloniaProperty property, string brush)
        where T : Control
    {
        control[!property] = control.GetResourceObservable("Fex" + brush).ToBinding();
        return control;
    }

    public static TextBlock Glyph(string glyph, double size = 14) => new()
    {
        Text = glyph,
        FontFamily = IconFont,
        FontSize = size,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>The folder behind it is yellow in every theme.</summary>
    private static readonly IBrush SymbolBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x4A, 0x30, 0x00));

    /// <summary>Draws the symbol of a folder on its icon.</summary>
    public static void DrawSymbol(DrawingContext context, FolderSymbol symbol, Rect icon)
    {
        var glyph = symbol switch
        {
            FolderSymbol.Person => "\uEA8C",
            FolderSymbol.Picture => "\uEB9F",
            _ => null,
        };
        if (glyph is not null)
        {
            // In the middle of the folder's front, which is a little below that of the icon.
            var front = new Rect(icon.X, icon.Y + icon.Height * 0.24, icon.Width, icon.Height * 0.6);
            DrawGlyph(context, glyph, front, Math.Max(9, icon.Height * 0.45), SymbolBrush);
        }
    }

    public static void DrawGlyph(DrawingContext context, string glyph, Rect area, double size, IBrush brush)
    {
        var text = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(IconFont), size, brush);
        context.DrawText(text, new Point(area.Center.X - text.Width / 2, area.Center.Y - text.Height / 2));
    }

    /// <summary>A flat button with an icon. The name is its tooltip and what screen readers say.</summary>
    public static Button IconButton(string glyph, string name, Action? click = null, double width = 36)
    {
        var button = FlatButton(Glyph(glyph), click);
        button.Width = width;
        button.Height = 32;
        button.Padding = default;
        ToolTip.SetTip(button, name);
        AutomationProperties.SetName(button, name);
        return button;
    }

    public static Button FlatButton(object content, Action? click = null)
    {
        var button = new Button
        {
            Content = content,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        button.Classes.Add("flat");
        if (click is not null)
            button.Click += (_, _) => click();
        return button;
    }
}

/// <summary>Shows the Windows icon of an item.</summary>
internal sealed class ItemIcon : Control, IImageConsumer
{
    private readonly ImageCache _images;
    private readonly FolderItem _item;

    public ItemIcon(ImageCache images, FolderItem item, double size = 16)
    {
        _images = images;
        _item = item;
        Width = Height = size;
        VerticalAlignment = VerticalAlignment.Center;
    }

    /// <summary>Drawn while there is no icon.</summary>
    public string? Fallback { get; init; }

    public void OnImageLoaded() => InvalidateVisual();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (Fallback is not null && change.Property == TextElement.ForegroundProperty)
            InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        if (_images.Get(_item, (int)Math.Round(Width * scale), thumbnail: false, this) is { } image)
        {
            context.DrawImage(image, new Rect(Bounds.Size));
            Ui.DrawSymbol(context, _item.Symbol, new Rect(Bounds.Size));
        }
        else if (Fallback is not null)
        {
            Ui.DrawGlyph(context, Fallback, new Rect(Bounds.Size), Width, TextElement.GetForeground(this) ?? Brushes.Gray);
        }
    }
}
