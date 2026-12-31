using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using Fex.Previews.BuiltIn;
using SkiaSharp;

namespace Fex.Previews.Tests;

public sealed class SvgTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("fex-test-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string Svg(string content, string size = "width='50' height='50'") =>
        $"<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' {size}>{content}</svg>";

    private async Task<PreviewResult> Preview(string svg, int width = 400, int height = 400, bool isDark = false)
    {
        var path = Path.Combine(_folder, "a.svg");
        await File.WriteAllTextAsync(path, svg);
        var request = new PreviewRequest(path, width, height, 1, isDark);
        var direct = await new SvgPreviewPlugin().CreatePreview(request, CancellationToken.None);
        var wrapped = await new SerializingPlugin(new SvgPreviewPlugin()).CreatePreview(request, CancellationToken.None);
        Assert.Equal(SerializingPlugin.Write(direct).Bytes, SerializingPlugin.Write(wrapped).Bytes);
        return wrapped;
    }

    private async Task<PreviewResult.Image> Draw(string svg, int width = 400, int height = 400, bool isDark = false) =>
        Assert.IsType<PreviewResult.Image>(await Preview(svg, width, height, isDark));

    private static SKColor At(PreviewResult.Image image, int x, int y)
    {
        var p = image.Pixels.AsSpan(y * image.Stride + x * 4, 4);
        return new SKColor(p[2], p[1], p[0], p[3]);
    }

    [Fact]
    public async Task Small_icon_fills_the_space_and_is_sharp()
    {
        var image = await Draw(Svg("<path d='M2 2h12v12H2z' fill='red'/>", "width='16' height='16'"), 800, 800);

        Assert.Equal((800, 800, 16, 16, true), (image.Width, image.Height, image.OriginalWidth, image.OriginalHeight, image.IsScalable));
        Assert.Equal(SKColors.Red, At(image, 400, 400));
        Assert.InRange(Enumerable.Range(0, 800).Count(x => At(image, x, 400).Alpha is > 0 and < 255), 0, 2);
    }

    [Theory]
    [InlineData("width='2000' height='500'", 400, 100, 2000, 500)]
    [InlineData("viewBox='0 0 10 40'", 100, 400, 10, 40)]
    [InlineData("width='0.5' height='0.5'", 400, 400, 1, 1)]
    public async Task Keeps_its_proportions(string size, int width, int height, int ownWidth, int ownHeight)
    {
        var image = await Draw(Svg("<rect width='100%' height='100%' fill='red'/>", size));

        Assert.Equal((width, height, ownWidth, ownHeight), (image.Width, image.Height, image.OriginalWidth, image.OriginalHeight));
    }

    [Fact]
    public async Task Drawing_without_a_size()
    {
        var image = await Draw(Svg("<rect x='10' y='10' width='30' height='30' fill='red'/>", ""));

        Assert.InRange(Math.Max(image.Width, image.Height), 399, 400);
        Assert.Contains(SKColors.Red, Enumerable.Range(0, image.Height).Select(y => At(image, image.Width / 2, y)));
    }

    [Fact]
    public async Task Usual_features()
    {
        var image = await Draw("""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd" [<!ENTITY color "#f00">]>
            <!-- comment -->
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" viewBox="0 0 400 100">
              <defs>
                <linearGradient id="a"><stop stop-color="#f00"/></linearGradient>
                <linearGradient id="b" xlink:href="#a"/>
                <pattern id="p" width="10" height="10" patternUnits="userSpaceOnUse"><rect width="10" height="10" fill="#0f0"/></pattern>
                <pattern id="q" xlink:href="#p" patternTransform="scale(2)"/>
                <clipPath id="c"><rect x="200" width="50" height="100"/></clipPath>
                <g id="u"><rect x="300" width="50" height="100" fill="blue"/></g>
              </defs>
              <style>.x { fill: url(#b); } @media screen { .y { fill: none } }</style>
              <rect class="x" width="50" height="100"/>
              <rect x="50" width="50" height="100" fill="&color;"/>
              <g fill="url(#q)"><rect x="100" width="50" height="100"/></g>
              <rect style="fill:lime;clip-path:url(#c);background:url(http://127.0.0.1:1/a)" x="150" width="200" height="100"/>
              <use xlink:href="#u"/>
              <a xlink:href="#u"><rect x="350" width="50" height="100" fill="red"/></a>
            </svg>

            <!-- end -->

            """);

        Assert.Equal(
            [SKColors.Red, SKColors.Red, SKColors.Lime, default, SKColors.Lime, default, SKColors.Blue, SKColors.Red],
            Enumerable.Range(0, 8).Select(i => At(image, i * 50 + 25, 50)));
    }

    [Theory]
    [InlineData("fex.svg")]
    [InlineData("fex-small.svg")]
    [InlineData("fex-wordmark-dark.svg")]
    [InlineData("fex-wordmark-light.svg")]
    public async Task Own_logos(string name)
    {
        var image = await Draw(await File.ReadAllTextAsync(Path.Combine(TestFolder(), "..", "..", "docs", "logo", name)));

        Assert.True(image.Pixels.Count(p => p != 0) > 10_000);
    }

    private static string TestFolder([CallerFilePath] string thisFile = "") => Path.GetDirectoryName(thisFile)!;

    [Fact]
    public async Task Embedded_pixels()
    {
        using var bitmap = new SKBitmap(4, 4);
        bitmap.Erase(SKColors.Red);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);

        var image = await Draw(Svg($"<image href='data:image/png;base64,{Convert.ToBase64String(png.ToArray())}' width='50' height='50'/>"));

        Assert.Equal(SKColors.Red, At(image, 200, 200));
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("<a/>")]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'><rect")]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg' width='-5' height='x'/>")]
    public async Task Damaged(string svg) => Assert.IsType<PreviewResult.Failed>(await Preview(svg));

    [Fact]
    public async Task Too_large_a_file() =>
        Assert.IsType<PreviewResult.Failed>(await Preview(Svg(new string(' ', SvgPreviewPlugin.MaxBytes))));

    [Fact]
    public async Task File_can_be_deleted_afterwards_and_a_missing_one_is_an_error()
    {
        await Draw(Svg("<rect width='9' height='9'/>"));
        var path = Path.Combine(_folder, "a.svg");
        File.Delete(path);

        await Assert.ThrowsAsync<FileNotFoundException>(
            () => new SvgPreviewPlugin().CreatePreview(new PreviewRequest(path, 100, 100, 1, false), CancellationToken.None));
    }

    [Fact]
    public async Task Cancellation() => await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SvgPreviewPlugin.Draw(
        Encoding.UTF8.GetBytes(Svg("<rect width='9' height='9'/>")), 100, 100, false, 1, new CancellationToken(true)));

    [Theory]
    [InlineData("black", false, false)]
    [InlineData("black", true, true)]
    [InlineData("white", false, true)]
    [InlineData("white", true, false)]
    [InlineData("#d02020", false, false)]
    [InlineData("#d02020", true, false)]
    [InlineData("#222", true, true)]
    [InlineData("#1b1b60", true, true)]
    [InlineData("#ffffe0", false, true)]
    public async Task Background_only_if_the_drawing_would_be_invisible(string color, bool isDark, bool hasBackground)
    {
        var image = await Draw(Svg($"<rect x='20' y='20' width='10' height='10' fill='{color}'/>"), isDark: isDark);

        var corner = At(image, 5, 5);
        Assert.Equal(hasBackground ? 255 : 0, corner.Alpha);
        if (hasBackground)
            Assert.True(Math.Abs(corner.Red - At(image, 200, 200).Red) > 128);
    }

    [Theory]
    [InlineData("fex.svg", false, false)]
    [InlineData("fex.svg", true, false)]
    [InlineData("fex-wordmark-dark.svg", false, true)]
    [InlineData("fex-wordmark-dark.svg", true, false)]
    [InlineData("fex-wordmark-light.svg", false, false)]
    [InlineData("fex-wordmark-light.svg", true, true)]
    public async Task Background_for_a_part_that_would_be_invisible(string name, bool isDark, bool hasBackground)
    {
        var image = await Draw(await File.ReadAllTextAsync(Path.Combine(TestFolder(), "..", "..", "docs", "logo", name)), isDark: isDark);

        Assert.Equal(hasBackground ? 255 : 0, At(image, 1, 1).Alpha);
    }

    [Fact]
    public async Task White_shape_with_a_black_outline_needs_no_background()
    {
        var image = await Draw(Svg("<rect x='10' y='10' width='30' height='30' fill='white' stroke='black' stroke-width='2'/>"));

        Assert.Equal(0, At(image, 5, 5).Alpha);
    }

    /// <summary>Everything stays on this computer: marker files that nobody can open, and a local listener.</summary>
    [Fact]
    public async Task Nothing_outside_of_the_file_is_touched()
    {
        foreach (var name in new[] { "png", "svg", "css", "txt", "dtd", "ttf" })
            File.WriteAllText(Path.Combine(_folder, "marker." + name), "x");
        var locks = Directory.GetFiles(_folder, "marker.*").Select(f => File.Open(f, FileMode.Open, FileAccess.Read, FileShare.None)).ToList();
        var touched = new ConcurrentQueue<string>();
        void OnException(object? sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
        {
            // Other tests in this process have files of their own.
            if (e.Exception is IOException or UnauthorizedAccessException
                && e.Exception.Message.Contains(Path.Combine(_folder, "marker"), StringComparison.OrdinalIgnoreCase))
                touched.Enqueue("file");
        }

        AppDomain.CurrentDomain.FirstChanceException += OnException;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var accepting = Accept();
        async Task Accept()
        {
            while (true)
            {
                using var client = await listener.AcceptTcpClientAsync();
                touched.Enqueue("network");
            }
        }

        var web = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
        string[] places = [web, new Uri(_folder + "\\").AbsoluteUri, "", _folder + "\\", @"\\127.0.0.1\none\"];
        static string Data(string svg) => "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
        const string box = "<rect width='50' height='50' fill='red'/>";
        (string Name, Func<string, string> Svg)[] ways =
        [
            ("picture", p => Svg($"<image href='{p}marker.png' width='50' height='50'/>{box}")),
            ("picture, old name", p => Svg($"<image xlink:href='{p}marker.png' width='50' height='50'/>{box}")),
            ("drawing as picture", p => Svg($"<image href='{p}marker.svg' width='50' height='50'/>{box}")),
            ("picture in an embedded drawing", p => Svg($"<image href='{Data(Svg($"<image href='{p}marker.png' width='50' height='50'/>"))}' width='50' height='50'/>{box}")),
            ("used element", p => Svg($"<use href='{p}marker.svg#a'/>{box}")),
            ("filter picture", p => Svg($"<filter id='f'><feImage href='{p}marker.png'/></filter><rect width='9' height='9' filter='url(#f)'/>{box}")),
            ("fill", p => Svg($"<rect width='50' height='50' fill='url({p}marker.svg#a)'/>{box}")),
            ("clip, mask, filter and marker", p => Svg($"<path d='M0 0L50 50' clip-path='url({p}marker.svg#a)' mask='url({p}marker.svg#a)' filter='url({p}marker.svg#a)' marker-start='url({p}marker.svg#a)'/>{box}")),
            ("gradient", p => Svg($"<linearGradient id='g' href='{p}marker.svg#a'/><rect width='9' height='9' fill='url(#g)'/>{box}")),
            ("text path and text reference", p => Svg($"<text><textPath href='{p}marker.svg#a'>x</textPath><tref href='{p}marker.svg#a'/></text>{box}")),
            ("style import", p => Svg($"<style>@import url('{p}marker.css');</style>{box}")),
            ("style import without url", p => Svg($"<style>@import '{p}marker.css';</style>{box}")),
            ("escaped style import", p => Svg($"<style>@\\69mport '{p}marker.css';</style>{box}")),
            ("style instruction", p => $"<?xml-stylesheet href='{p}marker.css' type='text/css'?>" + Svg(box)),
            ("style link", p => Svg($"<link xmlns='http://www.w3.org/1999/xhtml' rel='stylesheet' href='{p}marker.css'/>{box}")),
            ("font", p => Svg($"<style>@font-face {{ font-family: m; src: url('{p}marker.ttf'), url('{p}marker.svg#a') }} text {{ font-family: m }}</style><text y='20'>x</text>{box}")),
            ("SVG font", p => Svg($"<font-face font-family='m'><font-face-src><font-face-uri href='{p}marker.svg#a'/></font-face-src></font-face><text y='20' font-family='m'>x</text>{box}")),
            ("cursor and color profile", p => Svg($"<cursor id='c' href='{p}marker.png'/><color-profile name='n' href='{p}marker.txt'/><rect width='50' height='50' cursor='url(#c)' fill='red icc-color(n, 1)'/>{box}")),
            ("document type", p => $"<!DOCTYPE svg SYSTEM '{p}marker.dtd'>" + Svg(box)),
            ("entity", p => $"<!DOCTYPE svg [<!ENTITY e SYSTEM '{p}marker.txt'>]>" + Svg($"<text y='20'>&e;</text>{box}")),
            ("parameter entity", p => $"<!DOCTYPE svg [<!ENTITY % e SYSTEM '{p}marker.dtd'> %e;]>" + Svg(box)),
            ("base address", p => $"<svg xmlns='http://www.w3.org/2000/svg' xml:base='{p}' width='50' height='50'><image href='marker.png' width='50' height='50'/>{box}</svg>"),
            ("script", p => Svg($"<script href='{p}marker.txt'/>{box}")),
            ("foreign object", p => Svg($"<foreignObject width='50' height='50'><img xmlns='http://www.w3.org/1999/xhtml' src='{p}marker.png'/></foreignObject>{box}")),
        ];

        try
        {
            foreach (var (name, svg) in ways)
            {
                foreach (var place in places)
                {
                    var image = await Draw(svg(place));
                    Assert.Equal((name, place, SKColors.Red), (name, place, At(image, 300, 300)));
                }

                await Task.Delay(20, TestContext.Current.CancellationToken);
                Assert.Equal((name, ""), (name, string.Join(", ", touched.Distinct())));
            }

            // Without this, the checks above would prove nothing.
            Assert.ThrowsAny<IOException>(() => File.ReadAllText(Path.Combine(_folder, "marker.txt")));
            using (var client = new TcpClient())
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, TestContext.Current.CancellationToken);
            for (var i = 0; i < 100 && touched.Distinct().Count() < 2; i++)
                await Task.Delay(20, TestContext.Current.CancellationToken);
            Assert.Equal(["file", "network"], touched.Distinct().Order());
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= OnException;
            locks.ForEach(l => l.Dispose());
            listener.Stop();
            await Assert.ThrowsAnyAsync<Exception>(() => accepting);
        }
    }

    private static string Repeat(string text, int times) => string.Concat(Enumerable.Repeat(text, times));

    private static string Nested(int levels) => Repeat("<g>", levels) + "<rect width='9' height='9'/>" + Repeat("</g>", levels);

    /// <summary>Elements that each use the next one, possibly several times.</summary>
    /// <param name="use">With {0} for the name of the used element.</param>
    private static string Chain(string element, string use, int length, int times, int nesting = 0)
    {
        var parts = Enumerable.Range(0, length).Select(i =>
        {
            var content = i == length - 1 ? "<rect width='9' height='9'/>" : Repeat(use.Replace("{0}", $"n{i + 1}"), times);
            return $"<{element} id='n{i}'>{Repeat("<g>", nesting)}{content}{Repeat("</g>", nesting)}</{element.Split(' ')[0]}>";
        });
        return Svg(string.Concat(parts) + use.Replace("{0}", "n0"));
    }

    private const string Pattern = "pattern width='9' height='9' patternUnits='userSpaceOnUse'";

    public static TheoryData<string, string> Hostile
    {
        get
        {
            var data = new TheoryData<string, string>
            {
                { "nested", Svg(Nested(5000)) },
                { "nested a million times", Svg(Nested(500_000)) },
                { "entities", "<!DOCTYPE svg [<!ENTITY a 'aaaaaaaaaa'>" + string.Concat(Enumerable.Range(1, 9).Select(i =>
                    $"<!ENTITY {(char)('a' + i)} '{Repeat($"&{(char)('a' + i - 1)};", 10)}'>")) + "]>" + Svg("<text>&j;</text>") },
                { "many elements", Svg(Repeat("<g/>", SvgCleaner.MaxElements)) },
                { "using each other", Svg("<g id='a'><use href='#b'/></g><g id='b'><use href='#a'/></g><use href='#a'/>") },
                { "using itself", Svg("<g id='a'><use href='#a'/></g>") },
                { "pattern in what it inherits from", Svg("<g fill='url(#p)'><pattern id='p'><rect width='9' height='9'/></pattern><rect width='9' height='9'/></g>") },
                { "groups and references", Chain("g", "<use href='#{0}'/>", 20, 1, 20) },
                { "inherited pattern", Chain(Pattern, "<g fill='url(#{0})'>" + Repeat("<rect width='9' height='9'/>", 10) + "</g>", 9, 1) },
                { "inherited pattern in a style", Chain(Pattern, "<g style='fill:url(#{0})'>" + Repeat("<rect width='9' height='9'/>", 10) + "</g>", 9, 1) },
                { "inherited by a used element", Svg(
                    $"<g id='many'>{Repeat("<rect width='9' height='9'/>", 1000)}</g><{Pattern} id='p'>{Repeat("<rect width='9' height='9'/>", 1000)}</pattern><use href='#many' fill='url(#p)'/>") },
                { "marker for every point", Svg(
                    $"<marker id='m'>{Repeat("<rect width='9' height='9'/>", 1000)}</marker><path marker-mid='url(#m)' d='M0 0{Repeat("h1", 1000)}'/>") },
                { "inherited marker", Svg(
                    $"<marker id='m'>{Repeat("<rect width='9' height='9'/>", 1000)}</marker><g marker-mid='url(#m)'><path d='M0 0{Repeat("h1", 1000)}'/></g>") },
                { "same name twice", Svg($"<g id='a'/><g id='a'>{Repeat("<rect width='9' height='9'/>", 1000)}</g>{Repeat("<use href='#a'/>", 1000)}") },
            };
            (string Element, string Use)[] chains =
            [
                ("g", "<use href='#{0}'/>"), ("clipPath", "<rect width='9' height='9' clip-path='url(#{0})'/>"),
                ("mask", "<rect width='9' height='9' mask='url(#{0})'/>"), (Pattern, "<rect width='9' height='9' fill='url(#{0})'/>"),
            ];
            foreach (var (element, use) in chains)
            {
                data.Add($"chain of {element}", Chain(element, use, 5000, 1));
                data.Add($"multiplied {element}", Chain(element, use, 9, 10));
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Hostile))]
    public async Task Hostile_drawing_is_refused_quickly(string name, string svg)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            Assert.Null(SvgCleaner.Clean(Encoding.UTF8.GetBytes(svg)));
        }
        catch (System.Xml.XmlException)
        {
            // The entities.
        }

        Assert.True(watch.ElapsedMilliseconds < 30_000, $"{name}: {watch.ElapsedMilliseconds} ms");
        Assert.IsType<PreviewResult.Failed>(await Preview(svg));
    }

    [Fact]
    public async Task Hidden_references_are_not_followed()
    {
        // Counted as nothing, they would allow any multiplication.
        foreach (var reference in new[] { "#%61", "#xpointer(id(a))" })
        {
            var cleaned = Encoding.UTF8.GetString(SvgCleaner.Clean(Encoding.UTF8.GetBytes(Svg($"<g id='a'/><use href='{reference}'/>")))!);
            Assert.DoesNotContain("href=", cleaned);
        }

        var styled = Svg($"<style>g{{fill:url(#p)}} rect{{fill:red}}</style><{Pattern} id='p'><rect width='9' height='9'/></pattern><rect width='50' height='50'/>");
        Assert.DoesNotContain("url(", Encoding.UTF8.GetString(SvgCleaner.Clean(Encoding.UTF8.GetBytes(styled))!));
        Assert.Equal(SKColors.Red, At(await Draw(styled), 200, 200));
    }

    /// <summary>The limits must not only be safe for simple nesting.</summary>
    [Fact]
    public async Task Allowed_extremes_are_drawn()
    {
        await Draw(Svg(Nested(95)));
        await Draw(Chain("g", "<use href='#{0}'/>", 40, 1));
        await Draw(Chain("clipPath", "<rect width='9' height='9' clip-path='url(#{0})'/>", 40, 1));
        await Draw(Chain("mask", "<rect width='9' height='9' mask='url(#{0})'/>", 40, 1));
        await Draw(Svg(Repeat("<rect width='9' height='9'/>", 50_000)));
        await Draw(Svg("<rect width='1e9' height='1e9' fill='red'/>", "width='1e9' height='1e9'"));
        await Draw(Svg("<filter id='f' x='-9999' y='-9999' width='99999' height='99999' filterUnits='userSpaceOnUse'><feGaussianBlur stdDeviation='9999'/></filter><rect width='50' height='50' filter='url(#f)'/>"));
    }

    [Fact]
    public async Task Filters_that_use_what_is_behind_them()
    {
        const string blend = "<rect width='50' height='50' fill='red' filter='url(#f)'/>";
        var watch = Stopwatch.StartNew();

        await Draw(Svg($"<filter id='f'><feBlend in='SourceGraphic' in2='BackgroundImage' mode='multiply'/></filter>{Repeat(blend, 100)}", "width='50' height='50' enable-background='new'"));

        Assert.True(watch.ElapsedMilliseconds < 30_000, $"{watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task Pictures_that_grow_when_unpacked_are_left_out()
    {
        using var bitmap = new SKBitmap(new SKImageInfo(9000, 9000, SKColorType.Gray8, SKAlphaType.Opaque));
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);

        var image = await Draw(Svg(
            $"<rect width='50' height='50' fill='red'/><image href='data:image/png;base64,{Convert.ToBase64String(png.ToArray())}' width='50' height='50'/>"));

        Assert.Equal(SKColors.Red, At(image, 200, 200));
    }
}
