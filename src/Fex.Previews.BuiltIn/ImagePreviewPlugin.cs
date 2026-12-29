using SkiaSharp;

namespace Fex.Previews.BuiltIn;

/// <summary>Shows images upright and scaled down to the available space. Of animations, the first frame.</summary>
public sealed class ImagePreviewPlugin : IPreviewPlugin
{
    /// <summary>Four bytes each. Formats that cannot be decoded at a smaller size need all pixels in memory at once.</summary>
    internal const long MaxDecodedPixels = 200_000_000;

    public PreviewPluginInfo Info { get; } = new(
        "fex.image", "Images", [".png", ".jpg", ".jpeg", ".jpe", ".jfif", ".gif", ".bmp", ".dib", ".webp", ".ico"]);

    public Task<PreviewResult> CreatePreview(PreviewRequest request, CancellationToken cancellationToken)
    {
        using var file = PreviewFile.Open(request.Path);
        using var codec = SKCodec.Create(file);
        if (codec is null)
            return Task.FromResult<PreviewResult>(new PreviewResult.Failed("This image is damaged or has an unknown format."));

        // Everything is calculated for the stored image. A rotation swaps the sides of the available space.
        var stored = codec.Info;
        var isTurned = codec.EncodedOrigin >= SKEncodedOrigin.LeftTop;
        var (boxWidth, boxHeight) = isTurned ? (request.Height, request.Width) : (request.Width, request.Height);
        var scale = Math.Min(1f, Math.Min((float)boxWidth / stored.Width, (float)boxHeight / stored.Height));
        var width = Math.Max(1, (int)MathF.Round(stored.Width * scale));
        var height = Math.Max(1, (int)MathF.Round(stored.Height * scale));

        var decoded = DecodedSize(codec, scale, width, height);
        if ((long)decoded.Width * decoded.Height > MaxDecodedPixels)
        {
            return Task.FromResult<PreviewResult>(
                new PreviewResult.Failed($"This image is too large to preview ({stored.Width} x {stored.Height})."));
        }

        using var colors = SKColorSpace.CreateSrgb();
        using var bitmap = new SKBitmap(new SKImageInfo(
            decoded.Width, decoded.Height, SKColorType.Bgra8888, SKAlphaType.Premul, colors));
        var status = codec.GetPixels(bitmap.Info, bitmap.GetPixels());

        // An image whose end is missing is still worth showing.
        if (status is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
            return Task.FromResult<PreviewResult>(new PreviewResult.Failed("This image is damaged and can't be previewed."));
        cancellationToken.ThrowIfCancellationRequested();

        var (outputWidth, outputHeight) = isTurned ? (height, width) : (width, height);
        using var output = new SKBitmap(new SKImageInfo(
            outputWidth, outputHeight, SKColorType.Bgra8888, SKAlphaType.Premul, colors));
        output.Erase(SKColors.Transparent);
        using (var canvas = new SKCanvas(output))
        using (var image = SKImage.FromBitmap(bitmap))
        {
            canvas.SetMatrix(Upright(codec.EncodedOrigin, width, height));
            canvas.DrawImage(
                image, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }

        return Task.FromResult<PreviewResult>(new PreviewResult.Image(
            outputWidth, outputHeight, output.RowBytes, PreviewPixelFormat.Bgra32Premultiplied, output.Bytes,
            isTurned ? stored.Height : stored.Width, isTurned ? stored.Width : stored.Height));
    }

    /// <summary>JPEG and WebP can be decoded at a smaller size, which saves most of the time and memory.</summary>
    private static SKSizeI DecodedSize(SKCodec codec, float scale, int width, int height)
    {
        // Only some sizes are possible, and the offered one can be smaller than wanted.
        for (var s = scale; s < 1; s += 0.125f)
        {
            var size = codec.GetScaledDimensions(s);
            if (size.Width >= width && size.Height >= height)
                return size;
        }

        return codec.Info.Size;
    }

    private static SKMatrix Upright(SKEncodedOrigin origin, float w, float h) => origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
        _ => SKMatrix.Identity,
    };
}
