using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using SkiaSharp;
using Svg.Model;

namespace Fex.Spikes.Previews;

/// <summary>Whether a drawing can reach files or the network. Everything stays on this computer.</summary>
internal static class Safety
{
    public static void Run(string folder)
    {
        // Reads of these files fail and are noticed, because nobody else may open them meanwhile.
        using (var red = new SKBitmap(20, 20))
        {
            red.Erase(SKColors.Red);
            using var png = File.Create(Path.Combine(folder, "marker.png"));
            red.Encode(png, SKEncodedImageFormat.Png, 100);
        }

        File.WriteAllText(Path.Combine(folder, "marker.svg"), """<svg xmlns="http://www.w3.org/2000/svg" width="20" height="20"><rect id="a" width="20" height="20" fill="red"/></svg>""");
        File.WriteAllText(Path.Combine(folder, "marker.css"), "rect { fill: red }");
        File.WriteAllText(Path.Combine(folder, "marker.txt"), "secret");
        File.WriteAllText(Path.Combine(folder, "marker.dtd"), "<!ENTITY e 'secret'>");
        var locks = Directory.GetFiles(folder, "marker.*").Select(f => File.Open(f, FileMode.Open, FileAccess.Read, FileShare.None)).ToList();
        var touched = new ConcurrentQueue<string>();
        AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
        {
            if (e.Exception is IOException or UnauthorizedAccessException && e.Exception.Message.Contains("marker", StringComparison.Ordinal))
                touched.Enqueue("file");
        };

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                using var client = await listener.AcceptTcpClientAsync();
                touched.Enqueue("network");
                client.Client.LingerState = new LingerOption(true, 0);
            }
        });

        var web = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
        var file = new Uri(folder + "\\").AbsoluteUri;
        string[] places = [web, file, "", folder + "\\", @"\\127.0.0.1\none\"];
        string Data(string svg) => "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
        (string Name, Func<string, string> Svg)[] ways =
        [
            ("picture", p => Svg($"<image href='{p}marker.png' width='50' height='50'/>")),
            ("picture, old name", p => Svg($"<image xlink:href='{p}marker.png' width='50' height='50'/>")),
            ("drawing as picture", p => Svg($"<image href='{p}marker.svg' width='50' height='50'/>")),
            ("picture in an embedded drawing", p => Svg($"<image href='{Data(Svg($"<image href='{p}marker.png' width='50' height='50'/>"))}' width='50' height='50'/>")),
            ("used element", p => Svg($"<use href='{p}marker.svg#a'/>")),
            ("filter picture", p => Svg($"<filter id='f'><feImage href='{p}marker.png'/></filter><rect width='50' height='50' filter='url(#f)'/>")),
            ("fill", p => Svg($"<rect width='50' height='50' fill='url({p}marker.svg#a)'/>")),
            ("clip, mask, filter and marker", p => Svg($"<path d='M0 0L50 50' clip-path='url({p}marker.svg#a)' mask='url({p}marker.svg#a)' filter='url({p}marker.svg#a)' marker-start='url({p}marker.svg#a)'/>")),
            ("gradient", p => Svg($"<linearGradient id='g' href='{p}marker.svg#a'/><rect width='50' height='50' fill='url(#g)'/>")),
            ("text path and text reference", p => Svg($"<text><textPath href='{p}marker.svg#a'>x</textPath><tref href='{p}marker.svg#a'/></text>")),
            ("style import", p => Svg($"<style>@import url('{p}marker.css');</style><rect width='50' height='50'/>")),
            ("style instruction", p => $"<?xml-stylesheet href='{p}marker.css' type='text/css'?>" + Svg("<rect width='50' height='50'/>")),
            ("style link", p => Svg($"<link xmlns='http://www.w3.org/1999/xhtml' rel='stylesheet' href='{p}marker.css'/><rect width='50' height='50'/>")),
            ("font", p => Svg($"<style>@font-face {{ font-family: m; src: url('{p}marker.ttf'), url('{p}marker.svg#a') }} text {{ font-family: m }}</style><text y='20'>x</text>")),
            ("SVG font", p => Svg($"<font-face font-family='m'><font-face-src><font-face-uri href='{p}marker.svg#a'/></font-face-src></font-face><text y='20' font-family='m'>x</text>")),
            ("cursor and color profile", p => Svg($"<cursor id='c' href='{p}marker.png'/><color-profile name='n' href='{p}marker.txt'/><rect width='50' height='50' cursor='url(#c)' fill='red icc-color(n, 1)'/>")),
            ("document type", p => $"<!DOCTYPE svg SYSTEM '{p}marker.dtd'>" + Svg("<text>&e;</text>")),
            ("entity", p => $"<!DOCTYPE svg [<!ENTITY e SYSTEM '{p}marker.txt'>]>" + Svg("<text y='20'>&e;</text>")),
            ("parameter entity", p => $"<!DOCTYPE svg [<!ENTITY % e SYSTEM '{p}marker.dtd'> %e;]>" + Svg("<text>x</text>")),
            ("base address", p => $"<svg xmlns='http://www.w3.org/2000/svg' xml:base='{p}' width='50' height='50'><image href='marker.png' width='50' height='50'/></svg>"),
            ("script", p => Svg($"<script href='{p}marker.txt'/><rect width='50' height='50'/>")),
            ("foreign object", p => Svg($"<foreignObject width='50' height='50'><img xmlns='http://www.w3.org/1999/xhtml' src='{p}marker.png'/></foreignObject>")),
        ];

        string Try(string svg, SvgParameters? parameters, bool clean = false)
        {
            touched.Clear();
            try
            {
                if (clean)
                {
                    if (Cleaning.Clean(svg) is not { } copy)
                        return "refused";
                    svg = copy;
                }

                Drawing.Draw(svg, 50, parameters, new Uri(Path.Combine(folder, "drawing.svg")))?.Dispose();
            }
            catch (Exception e)
            {
                touched.Enqueue(e.GetType().Name);
            }

            Thread.Sleep(30);
            return string.Join(", ", touched.Distinct());
        }

        static bool Reached(string result) => result.Contains("file", StringComparison.Ordinal) || result.Contains("network", StringComparison.Ordinal);

        foreach (var (name, svg) in ways)
        {
            var safe = places.Select(p => Try(svg(p), Drawing.Safe)).ToList();
            var open = places.Take(4).Select(p => Try(svg(p), null)).ToList();
            Report.That($"{name}: [{string.Join(" | ", safe.Distinct().Where(r => r.Length > 0))}]   without the settings: [{string.Join(" | ", open.Distinct().Where(r => r.Length > 0))}]",
                !safe.Any(Reached));
            var cleaned = places.Select(p => Try(svg(p), Drawing.Safe, clean: true)).Distinct().Where(r => r.Length > 0).ToList();
            Report.That($"    cleaned first: [{string.Join(" | ", cleaned)}]", !cleaned.Any(Reached));
        }

        Console.WriteLine($"       usual document type: [{Try(DocumentType + Svg("<rect width='9' height='9'/>"), Drawing.Safe)}], cleaned: [{Try(DocumentType + Svg("<rect width='9' height='9'/>"), Drawing.Safe, true)}]");

        // Without this, the checks above would prove nothing.
        Report.That("the default settings do read files, and that is noticed", Reached(Try(ways[0].Svg(file), null)));
        Report.That("the default settings do use the network, and that is noticed", Reached(Try(ways[0].Svg(web), null)));

        var bomb = "<!DOCTYPE svg [<!ENTITY a 'aaaaaaaaaa'>" + string.Concat(Enumerable.Range(1, 9).Select(i =>
            $"<!ENTITY {(char)('a' + i)} '{string.Concat(Enumerable.Repeat($"&{(char)('a' + i - 1)};", 10))}'>")) + "]>";
        var before = GC.GetTotalAllocatedBytes();
        string result = "";
        var time = Report.Time(() => result = Try(bomb + Svg("<text>&j;</text>"), Drawing.Safe));
        Console.WriteLine($"       entities that grow to 10 GB: {result}, {time:0} ms, {(GC.GetTotalAllocatedBytes() - before) / 1e6:0} MB");
        time = Report.Time(() => result = Try(bomb + Svg("<text>&j;</text>"), Drawing.Safe, true));
        Console.WriteLine($"       the same, cleaned: {result}, {time:0} ms");
        var loop = Svg("<g id='a'><use href='#b'/></g><g id='b'><use href='#a'/></g><use href='#a'/>");
        time = Report.Time(() => result = Try(loop, Drawing.Safe));
        Console.WriteLine($"       elements that use each other: {(result.Length == 0 ? "drawn" : result)}, {time:0} ms");
        foreach (var levels in new[] { 1000, 5000 })
        {
            // On a thread with the usual stack, because an overflow would end the whole app.
            var deep = Svg(string.Concat(Enumerable.Repeat("<g>", levels)) + "<rect width='9' height='9'/>" + string.Concat(Enumerable.Repeat("</g>", levels)));
            Hostile($"{levels} nested groups", deep);
        }

        Hostile("90 nested groups", Svg(string.Concat(Enumerable.Repeat("<g>", 90)) + "<rect width='9' height='9'/>" + string.Concat(Enumerable.Repeat("</g>", 90))));
        foreach (var way in new[] { "<use href='#{0}'/>", "<rect width='9' height='9' clip-path='url(#{0})'/>", "<rect width='9' height='9' mask='url(#{0})'/>", "<rect width='9' height='9' fill='url(#{0})'/>" })
        {
            var tag = way.Contains("clip") ? "clipPath" : way.Contains("mask") ? "mask" : way.Contains("fill") ? "pattern width='9' height='9' patternUnits='userSpaceOnUse'" : "g";
            string Chain(int length, int times) => Svg(string.Concat(Enumerable.Range(0, length).Select(i =>
                $"<{tag} id='n{i}'>{(i == length - 1 ? "<rect width='9' height='9'/>" : string.Concat(Enumerable.Repeat(way.Replace("{0}", $"n{i + 1}"), times)))}</{tag.Split(' ')[0]}>")) + way.Replace("{0}", "n0"));
            Hostile($"chain of 5000: {way}", Chain(5000, 1));
            Hostile($"10 x 10 x ... 9 times: {way}", Chain(9, 10));
            Hostile($"chain of 40: {way}", Chain(40, 1));
        }

        Hostile("100,000 rectangles", Svg(string.Concat(Enumerable.Repeat("<rect width='9' height='9'/>", 100_000))));
        Hostile("huge blur", Svg("<filter id='f' x='-9999' y='-9999' width='99999' height='99999' filterUnits='userSpaceOnUse'><feGaussianBlur stdDeviation='9999'/></filter><rect width='50' height='50' filter='url(#f)'/>"));
        Hostile("huge size", "<svg xmlns='http://www.w3.org/2000/svg' width='1e9' height='1e9'><rect width='1e9' height='1e9' fill='red'/></svg>");

        // Cleaned, and on a thread with the usual stack, because an overflow would end the whole app.
        void Hostile(string what, string drawing)
        {
            Console.WriteLine($"       starting {what}");
            Console.Out.Flush();
            time = Report.Time(() => { var t = new Thread(() => result = Try(drawing, Drawing.Safe, true)) { IsBackground = true }; t.Start(); if (!t.Join(5000)) result = "NOT FINISHED"; });
            Report.That($"    {(result.Length == 0 ? "drawn" : result)}, {time:0} ms", result != "NOT FINISHED");
        }

        locks.ForEach(l => l.Dispose());
    }

    private const string DocumentType = "<?xml version='1.0' encoding='UTF-8'?><!DOCTYPE svg PUBLIC '-//W3C//DTD SVG 1.1//EN' 'http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd'>";

    private static string Svg(string content) =>
        $"<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' width='50' height='50'>{content}</svg>";
}
