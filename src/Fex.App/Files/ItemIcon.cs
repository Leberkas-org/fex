using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Fex.App.Appearance;
using Fex.Core.Files;

namespace Fex.App.Files;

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
