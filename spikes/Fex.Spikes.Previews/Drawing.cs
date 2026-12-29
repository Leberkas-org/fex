using System.Text;
using SkiaSharp;
using Svg;
using Svg.Model;
using Svg.Skia;

namespace Fex.Spikes.Previews;

internal static class Drawing
{
    /// <summary>The library's settings for untrusted content.</summary>
    public static readonly SvgParameters Safe = new(null, null, null, new SvgDocumentLoadOptions
    {
        ProcessingMode = SvgProcessingMode.SecureStatic,
        ExternalResources = SvgExternalResourcePolicy.SameDocumentAndDataOnly,
    });

    public static SKBitmap? Draw(string svg, int size, SvgParameters? parameters, Uri? address = null)
    {
        using var drawing = new SKSvg();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg));
        var picture = address is null ? drawing.Load(stream, parameters) : drawing.Load(stream, parameters, address);
        if (picture is null || picture.CullRect.Width <= 0 || picture.CullRect.Height <= 0)
            return null;
        var scale = size / Math.Max(picture.CullRect.Width, picture.CullRect.Height);
        var bitmap = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(scale);
        canvas.Translate(-picture.CullRect.Left, -picture.CullRect.Top);
        canvas.DrawPicture(picture);
        canvas.Flush();
        return bitmap;
    }

    public static int Count(SKBitmap? bitmap, Func<SKColor, bool> match) => bitmap?.Pixels.Count(match) ?? 0;

    public static bool IsRed(SKColor c) => c is { Red: > 200, Green: < 60, Blue: < 60, Alpha: > 200 };

    public static bool IsGreen(SKColor c) => c is { Green: > 200, Red: < 60, Blue: < 60, Alpha: > 200 };

    public static void Run(string folder)
    {
        const string svg = """
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 200">
              <defs>
                <linearGradient id="g"><stop offset="0" stop-color="#4af"/><stop offset="1" stop-color="#a4f"/></linearGradient>
                <filter id="f"><feGaussianBlur stdDeviation="2"/></filter>
                <clipPath id="c"><circle cx="150" cy="50" r="30"/></clipPath>
              </defs>
              <style>.box { fill: url(#g) } text { font-family: "Segoe UI"; font-size: 24px }</style>
              <rect class="box" x="10" y="10" width="90" height="80" rx="12"/>
              <rect x="110" y="10" width="80" height="80" fill="#0f0" clip-path="url(#c)"/>
              <circle cx="50" cy="150" r="20" fill="#f00" filter="url(#f)"/>
              <text x="80" y="130" fill="#000">Grüße Wj</text>
              <text x="80" y="170" fill="#000" text-decoration="underline">日本語 عربى</text>
            </svg>
            """;
        SKBitmap? bitmap = null;
        var first = Report.Time(() => bitmap = Draw(svg, 600, Safe));
        var later = Enumerable.Range(0, 20).Select(_ => Report.Time(() => Draw(svg, 600, Safe)?.Dispose())).ToList();
        Report.That("the drawing has a gradient, a clipped shape and a blurred circle",
            Count(bitmap, IsGreen) > 1000 && Count(bitmap, IsRed) > 100 && bitmap!.GetPixel(150, 150) is { Blue: > 200, Alpha: 255 });
        Report.That("and text", Count(bitmap, c => c is { Alpha: > 200, Red: < 40, Green: < 40, Blue: < 40 }) > 500);
        using (var file = File.Create(Path.Combine(folder, "drawing.png")))
            bitmap!.Encode(file, SKEncodedImageFormat.Png, 100);
        Console.WriteLine($"       first drawing {first:0} ms, later ones: {Report.Range(later)}");

        var icon = Draw("""<svg xmlns="http://www.w3.org/2000/svg" width="16" height="16"><path d="M2 2h12v12H2z" fill="red"/></svg>""", 800, Safe)!;
        var edge = Enumerable.Range(0, 800).Count(x => icon.GetPixel(x, 400).Alpha is > 0 and < 255);
        Report.That($"a 16 x 16 icon at 800 pixels has sharp edges ({edge} soft pixels in a row)", edge <= 2 && IsRed(icon.GetPixel(400, 400)));

        // The two trim warnings are about converting the units of these.
        var units = Draw("""
            <svg xmlns="http://www.w3.org/2000/svg" width="100" height="100"><style>.w { width: 20px; height: 1em; font-size: 20px }</style>
            <rect x="50" y="50" width="30" height="10" fill="red" transform="rotate(180)" style="transform-origin: 50px 50px"/>
            <rect class="w" x="60" y="60" fill="#0f0"/></svg>
            """, 100, Safe)!;
        Report.That($"units in styles: turned {Count(units, IsRed)} of 300, sized {Count(units, IsGreen)} of 400",
            IsRed(units.GetPixel(30, 45)) && Count(units, IsRed) == 300 && Count(units, IsGreen) == 400);

        foreach (var (name, text) in new[] { ("not XML", "hello"), ("cut off", svg[..300]), ("another XML", "<a/>"), ("empty", "") })
        {
            string result;
            try { result = Draw(text, 100, Safe) is null ? "nothing" : "a picture"; }
            catch (Exception e) { result = e.GetType().Name; }
            Console.WriteLine($"       damaged, {name}: {result}");
        }
    }
}
