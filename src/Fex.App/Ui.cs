using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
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

    public void OnImageLoaded() => InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        if (_images.Get(_item, (int)Math.Round(Width * scale), thumbnail: false, this) is { } image)
            context.DrawImage(image, new Rect(Bounds.Size));
    }
}
