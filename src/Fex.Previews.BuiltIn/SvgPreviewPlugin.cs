using System.Runtime.InteropServices;
using SkiaSharp;
using Svg;
using Svg.Model;
using Svg.Skia;

namespace Fex.Previews.BuiltIn;

/// <summary>Shows drawings as still pictures that fill the available space.</summary>
public sealed class SvgPreviewPlugin : IPreviewPlugin
{
    internal const int MaxBytes = 10 * 1024 * 1024;

    /// <summary>For untrusted content. Not sufficient, see <see cref="SvgCleaner"/>.</summary>
    private static readonly SvgParameters Safe = new(null, null, null, new SvgDocumentLoadOptions
    {
        ProcessingMode = SvgProcessingMode.SecureStatic,
        ExternalResources = SvgExternalResourcePolicy.SameDocumentAndDataOnly,
    });

    public PreviewPluginInfo Info { get; } = new("fex.svg", "SVG drawings", [".svg"]);

    public async Task<PreviewResult> CreatePreview(PreviewRequest request, CancellationToken cancellationToken)
    {
        byte[] content;
        await using (var file = PreviewFile.Open(request.Path))
        {
            if (file.Length > MaxBytes)
                return new PreviewResult.Failed("This drawing is too large to preview.");
            var buffer = new byte[MaxBytes + 1];
            var read = await file.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
            if (read > MaxBytes)
                return new PreviewResult.Failed("This drawing is too large to preview.");
            content = buffer[..read];
        }

        return await Draw(content, request.Width, request.Height, request.IsDark, double.MaxValue, cancellationToken)
            ?? (PreviewResult)new PreviewResult.Failed("This drawing is damaged or too complex and can't be previewed.");
    }

    /// <summary>Null if it cannot be drawn.</summary>
    /// <param name="maxScale">How much it may be enlarged to fill the space.</param>
    internal static Task<PreviewResult.Image?> Draw(
        byte[] svg, int width, int height, bool isDark, double maxScale, CancellationToken cancellationToken)
    {
        // The library calls itself for every level. Threads of the pool have a much smaller stack.
        var result = new TaskCompletionSource<PreviewResult.Image?>(TaskCreationOptions.RunContinuationsAsynchronously);
        new Thread(
            () =>
            {
                try
                {
                    result.SetResult(DrawNow(svg, width, height, isDark, maxScale, cancellationToken));
                }
                catch (OperationCanceledException)
                {
                    result.SetCanceled(cancellationToken);
                }
                catch (Exception)
                {
                    // Damaged drawings cause all kinds of errors in the library.
                    result.SetResult(null);
                }
            },
            16 * 1024 * 1024) { IsBackground = true, Name = "SVG preview" }.Start();
        return result.Task;
    }

    private static PreviewResult.Image? DrawNow(
        byte[] svg, int width, int height, bool isDark, double maxScale, CancellationToken cancellationToken)
    {
        if (SvgCleaner.Clean(svg) is not { } cleaned)
            return null;
        cancellationToken.ThrowIfCancellationRequested();
        using var drawing = new SKSvg();
        using var stream = new MemoryStream(cleaned);
        if (drawing.Load(stream, Safe) is not { CullRect: { Width: > 0, Height: > 0 } bounds } picture
            || !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height))
            return null;
        cancellationToken.ThrowIfCancellationRequested();

        var scale = (float)Math.Min(maxScale, Math.Min(width / bounds.Width, height / bounds.Height));
        using var bitmap = new SKBitmap(new SKImageInfo(
            Math.Clamp((int)MathF.Round(bounds.Width * scale), 1, width), Math.Clamp((int)MathF.Round(bounds.Height * scale), 1, height),
            SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Scale(bitmap.Width / bounds.Width, bitmap.Height / bounds.Height);
            canvas.Translate(-bounds.Left, -bounds.Top);
            canvas.DrawPicture(picture);
        }

        if (Background(bitmap, isDark) is { } background)
        {
            using var copy = bitmap.Copy();
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(background);
            canvas.DrawBitmap(copy, 0, 0);
        }

        return new PreviewResult.Image(
            bitmap.Width, bitmap.Height, bitmap.RowBytes, PreviewPixelFormat.Bgra32Premultiplied, bitmap.Bytes,
            Rounded(bounds.Width), Rounded(bounds.Height), IsScalable: true);
    }

    private static int Rounded(float size) => (int)Math.Clamp(MathF.Round(size), 1, 1_000_000);

    /// <summary>
    /// Many drawings are made for a light or a dark page only. Decides by the pixels beside transparent ones, because everything
    /// else has a contrast of its own.
    /// </summary>
    private static SKColor? Background(SKBitmap bitmap, bool isDark)
    {
        const int light = 0xFF, dark = 0x19;
        var pixels = MemoryMarshal.Cast<byte, uint>(bitmap.GetPixelSpan());
        var width = bitmap.RowBytes / 4;
        int edges = 0, lostOnLight = 0, lostOnDark = 0;
        for (var y = 2; y < bitmap.Height - 2; y++)
        {
            for (var x = 2; x < bitmap.Width - 2; x++)
            {
                var at = y * width + x;
                if (pixels[at] >> 24 < 64
                    || !(IsClear(pixels[at - 2]) || IsClear(pixels[at + 2]) || IsClear(pixels[at - 2 * width]) || IsClear(pixels[at + 2 * width])))
                    continue;
                edges++;
                lostOnLight += IsClose(pixels[at], light) ? 1 : 0;
                lostOnDark += IsClose(pixels[at], dark) ? 1 : 0;
            }
        }

        var (own, other) = isDark ? (lostOnDark, lostOnLight) : (lostOnLight, lostOnDark);
        if (own <= edges / 5 || other >= own)
            return null;
        return isDark ? new SKColor(light, light, light) : new SKColor(dark, dark, dark);

        static bool IsClear(uint pixel) => pixel >> 24 < 32;

        // Half brightness, half color: red is visible on dark gray although it is not much brighter.
        static bool IsClose(uint pixel, int gray)
        {
            // The colors are multiplied with alpha already.
            var alpha = (int)(pixel >> 24);
            gray = gray * alpha / 255;
            int r = (int)(pixel >> 16 & 0xFF), g = (int)(pixel >> 8 & 0xFF), b = (int)(pixel & 0xFF);
            var brightness = Math.Abs((r * 77 + g * 150 + b * 29 >> 8) - gray);
            var color = Math.Max(Math.Abs(r - gray), Math.Max(Math.Abs(g - gray), Math.Abs(b - gray)));
            return (brightness + color) / 2 < 48 * alpha / 255;
        }
    }
}
