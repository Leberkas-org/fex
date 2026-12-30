using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Fex.Previews.BuiltIn;
using SkiaSharp;

namespace Fex.Previews.Tests;

public sealed class MarkdownTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("fex-test-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string PathOf(string name)
    {
        var path = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    private async Task<PreviewResult> Preview(byte[] content)
    {
        var path = PathOf("page.md");
        await File.WriteAllBytesAsync(path, content);
        var request = new PreviewRequest(path, 400, 600, 1, false);
        var plugin = new MarkdownPreviewPlugin { ColorBudget = TimeSpan.FromSeconds(20) };
        var direct = await plugin.CreatePreview(request, CancellationToken.None);
        var wrapped = await new SerializingPlugin(plugin).CreatePreview(request, CancellationToken.None);
        Assert.Equal(SerializingPlugin.Write(direct).Bytes, SerializingPlugin.Write(wrapped).Bytes);
        Assert.Equal(direct.GetType(), wrapped.GetType());
        return wrapped;
    }

    private async Task<PreviewResult.Document> Page(string text) =>
        Assert.IsType<PreviewResult.Document>(await Preview(Encoding.UTF8.GetBytes(text)));

    /// <summary>A short notation of a page.</summary>
    private async Task<string> Read(string text) => Describe((await Page(text)).Blocks);

    private static string Describe(IEnumerable<DocumentBlock> blocks) => string.Join(" ", blocks.Select(b => b switch
    {
        DocumentBlock.Heading h => $"h{h.Level}#{h.Name}({Describe(h.Text)})",
        DocumentBlock.Paragraph p => $"p({Describe(p.Text)})",
        DocumentBlock.BulletList l => $"list{l.FirstNumber}({string.Join(", ", l.Items.Select(i => (i.IsDone is { } d ? d ? "[x]" : "[ ]" : "") + Describe(i.Blocks)))})",
        DocumentBlock.Quote q => $"quote({Describe(q.Blocks)})",
        DocumentBlock.Code c => $"code({c.Text}|{string.Join(",", (c.Spans ?? []).Select(s => s.Style))})",
        DocumentBlock.Grid g => $"table({string.Join("|", g.Columns.Select(c => $"{c.Alignment}:{Describe(c.Header.Blocks)}"))}/{string.Join("/", g.Rows.Select(r => string.Join("|", r.Select(c => Describe(c.Blocks)))))})",
        DocumentBlock.Picture i => $"picture({i.Description} {i.Image.Width}x{i.Image.Height} {i.Width}{(i.Link is null ? "" : "->" + i.Link)})",
        _ => b.GetType().Name,
    }));

    private static string Describe(IEnumerable<DocumentRun> runs) => string.Concat(runs.Select(r =>
        (r.Style == RunStyle.None && r.Link is null ? r.Text : $"{{{(r.Style == RunStyle.None ? "" : r.Style + ":")}{r.Text}{(r.Link is null ? "" : "->" + r.Link)}}}").Replace("\n", "\\n")));

    [Theory]
    [InlineData("# One\n\nTwo\n===\n\n###### *Six* `x`", "h1#one(One) h1#two(Two) h6#six-x({Italic:Six} {Code:x})")]
    [InlineData("a *b* **c** ***d*** ~~e~~ `f` ~g~", "p(a {Italic:b} {Bold:c} {Bold, Italic:d} {Strikethrough:e} {Code:f} ~g~)")]
    [InlineData("one\ntwo  \nthree\\\nfour", "p(one two\\nthree\\nfour)")]
    [InlineData("- a\n- b\n  - c\n", "list(p(a), p(b) list(p(c)))")]
    [InlineData("3. a\n4. b", "list3(p(a), p(b))")]
    [InlineData("- [x] a\n- [ ] b\n- c", "list([x]p(a), [ ]p(b), p(c))")]
    [InlineData("> a\n> > b", "quote(p(a) quote(p(b)))")]
    [InlineData("a\n\n---\n\nb", "p(a) Line p(b)")]
    [InlineData("| a | b | c |\n|---|:-:|--:|\n| 1 | **2** | |\n| 3 |", "table(Left:p(a)|Center:p(b)|Right:p(c)/p(1)|p({Bold:2})|/p(3)||)")]
    [InlineData("```csharp\nreturn 5;\n```", "code(return 5;|Keyword,Number)")]
    [InlineData("```unknown\nreturn 5;\n```", "code(return 5;|)")]
    [InlineData("    indented", "code(indented|)")]
    [InlineData("---\ntitle: x\n---\n# A", "code(title: x|Tag,String) h1#a(A)")]
    [InlineData("&amp; &copy; \\* 5 < 6", "p(& © * 5 < 6)")]
    [InlineData("**open and *more", "p(**open and *more)")]
    public async Task Elements(string text, string expected) => Assert.Equal(expected, await Read(text));

    [Theory]
    [InlineData("[a **b**](https://x.y/z)", "p({a ->https://x.y/z}{Bold:b->https://x.y/z})")]
    [InlineData("[a](docs/b%20c.md#d)", "p({a->docs/b%20c.md#d})")]
    [InlineData("[a](#one)", "p({a->#one})")]
    [InlineData("[a][b]\n\n[b]: https://x.y", "p({a->https://x.y})")]
    [InlineData("see https://x.y and <mailto:a@b.c>", "p(see {https://x.y->https://x.y} and {mailto:a@b.c->mailto:a@b.c})")]
    [InlineData("[a](javascript:alert(1))", "p({a->javascript:alert(1)})")]
    public async Task Links(string text, string expected) => Assert.Equal(expected, await Read(text));

    [Theory]
    [InlineData("<p align=\"center\">\n  Some <b>bold</b>\n  text &amp; more<br>next\n</p>", "p(Some bold text & more\\nnext)")]
    [InlineData("<div>one</div><div>two</div>", "p(one) p(two)")]
    [InlineData("a <kbd>Ctrl</kbd> b<br/>c", "p(a Ctrl b\\nc)")]
    [InlineData("<script>\nalert('x')\n</script>\n\nafter", "p(after)")]
    [InlineData("before <script>alert('x')</script> after", "p(before  after)")]
    [InlineData("<style>\np { color: red }\n</style>", "")]
    [InlineData("<div><script>alert('<b>')</script>text</div>", "p(text)")]
    [InlineData("<!-- note -->\n\na <!-- note --> b", "p(a  b)")]
    [InlineData("<img src=\"https://x.y/a.png\" alt=\"Logo &amp; more\">", "p({MissingPicture:Logo & more})")]
    [InlineData("<img src='https://x.y/a.png'>", "p({MissingPicture:Picture})")]
    [InlineData("<div>5 < 6 <unfinished", "p(5 < 6 <unfinished)")]
    public async Task Html(string text, string expected) => Assert.Equal(expected, await Read(text));

    [Fact]
    public async Task Long_page_is_cut_between_blocks()
    {
        var page = await Page(string.Concat(Enumerable.Range(0, 5000).Select(i => $"Paragraph {i} with some text.\n\n")));

        Assert.True(page.IsShortened);
        Assert.InRange(page.Blocks.Count, 500, 1100);
        Assert.EndsWith("with some text.", Assert.IsType<DocumentBlock.Paragraph>(page.Blocks[^1]).Text[0].Text);
        Assert.False((await Page("short")).IsShortened);
    }

    [Fact]
    public async Task Other_encodings_line_ends_and_empty_files()
    {
        Assert.Equal("h1#grüße(Grüße) p(a b)", Describe(
            Assert.IsType<PreviewResult.Document>(await Preview([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("# Grüße\r\n\r\na\r\nb")])).Blocks));
        Assert.Empty((await Page("")).Blocks);
    }

    [Fact]
    public async Task Text_plugin_takes_over_what_is_no_page()
    {
        Assert.IsType<PreviewResult.NotSupported>(await Preview([1, 2, 0, 0, 5, 0, 0, 0, 77, 200]));
        Assert.IsType<PreviewResult.NotSupported>(await Preview(Encoding.UTF8.GetBytes(new string('>', 20_000) + " x")));
        Assert.True(new MarkdownPreviewPlugin().Info.Priority > new TextPreviewPlugin().Info.Priority);
    }

    public static TheoryData<string> Deep => new(
        string.Concat(Enumerable.Repeat("> ", 30)) + "x",
        string.Concat(Enumerable.Range(0, 28).Select(i => new string(' ', i * 2) + "- x\n")),
        string.Concat(Enumerable.Repeat("[", 10_000)) + "x",
        string.Concat(Enumerable.Repeat("*a **b ", 4_000)),
        string.Concat(Enumerable.Repeat("![", 5_000)) + "x" + string.Concat(Enumerable.Repeat("](y)", 5_000)),
        string.Concat(Enumerable.Repeat("<div>", 6_000)),
        "|" + string.Concat(Enumerable.Repeat("a|", 5_000)) + "\n|" + string.Concat(Enumerable.Repeat("-|", 5_000)) + "\n|b|",
        string.Concat(Enumerable.Repeat("```\n", 8_000)),
        string.Concat(Enumerable.Repeat("[", 5_000)) + "x" + string.Concat(Enumerable.Repeat("](y)", 5_000)),
        string.Concat(Enumerable.Repeat("*a ", 5_000)) + string.Concat(Enumerable.Repeat("b* ", 5_000)),
        string.Concat(Enumerable.Repeat("[", 32_000)),
        string.Concat(Enumerable.Repeat("- ", 10_000)) + "x");

    [Theory]
    [MemberData(nameof(Deep))]
    public async Task Extreme_pages_end_quickly(string text)
    {
        var watch = Stopwatch.StartNew();

        await Preview(Encoding.UTF8.GetBytes(text));

        // The slowest needs one second on a fast computer. Without a good parser it would be minutes, also on a slow one.
        Assert.True(watch.ElapsedMilliseconds < 20_000, $"{watch.ElapsedMilliseconds} ms");
    }

    // Pictures

    private static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Red);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public async Task Pictures_beside_the_file()
    {
        File.WriteAllBytes(PathOf("a.png"), Png(20, 10));
        File.WriteAllBytes(PathOf("img/große Datei.png"), Png(800, 400));
        File.WriteAllText(PathOf("img/b.svg"), "<svg xmlns='http://www.w3.org/2000/svg' width='30' height='10'><rect width='30' height='10' fill='red'/></svg>\n");
        File.WriteAllText(PathOf("broken.png"), "x");

        Assert.Equal("picture(A 20x10 )", await Read("![A](a.png)"));
        Assert.Equal("p(text) picture(A 20x10 ) p(more)", await Read("text ![A](./img/../a.png?raw=true#x) more"));
        Assert.Equal("picture( 400x200 )", await Read("![](img/gro%C3%9Fe%20Datei.png)"));
        Assert.Equal("picture(S 30x10 ->https://x.y)", await Read("[![S](img\\b.svg)](https://x.y)"));
        Assert.Equal("picture(S 120x40 120)", await Read("<p><img src=\"img/b.svg\" alt=S width=\"120px\"></p>"));
        Assert.Equal("picture(A 10x5 10)", await Read("<img src=\"a.png\" alt=\"A\" width=\"10\"/>"));
        Assert.Equal("table(Left:picture(A 20x10 )/p(x))", await Read("| ![A](a.png) |\n|---|\n| x |"));
        Assert.Equal("picture(A 20x10 ) h1#a-name(Name)", await Read("# ![A](a.png) Name"));
        Assert.Equal("p({MissingPicture:B})", await Read("![B](broken.png)"));
        Assert.Equal("p({MissingPicture:N})", await Read("![N](none.png)"));
        Assert.Equal("p({MissingPicture:M})", await Read("![M](page.md)"));
    }

    [Fact]
    public async Task Limits_for_pictures()
    {
        File.WriteAllBytes(PathOf("a.png"), Png(20, 10));

        var page = await Page(string.Concat(Enumerable.Repeat("![A](a.png)\n\n", 30)));

        Assert.Equal(DocumentPictures.MaxPictures, page.Blocks.OfType<DocumentBlock.Picture>().Count());
        Assert.Equal(30, page.Blocks.Count);

        // Each has 400 x 1600 pixels of 4 bytes.
        File.WriteAllBytes(PathOf("large.png"), Png(1000, 4000));
        page = await Page(string.Concat(Enumerable.Repeat("![A](large.png)\n\n", 20)));
        Assert.Equal(DocumentPictures.MaxBytes / (400 * 1600 * 4), page.Blocks.OfType<DocumentBlock.Picture>().Count());
    }

    [Theory]
    [InlineData("a.png", "C:\\docs\\sub\\a.png")]
    [InlineData("./x/../a.png", "C:\\docs\\sub\\a.png")]
    [InlineData("../a%20b.png?x#y", "C:\\docs\\a b.png")]
    [InlineData("..\\..\\..\\..\\a.png", "C:\\a.png")]
    [InlineData("a:b.png", null)]
    [InlineData("/a.png", null)]
    [InlineData("\\a.png", null)]
    [InlineData("//server/share/a.png", null)]
    [InlineData("\\\\server\\share\\a.png", null)]
    [InlineData("%5C%5Cserver%5Cshare%5Ca.png", null)]
    [InlineData("%2F%2Fserver/share/a.png", null)]
    [InlineData(" //server/share/a.png", null)]
    [InlineData("\\\\?\\C:\\a.png", null)]
    [InlineData("\\\\.\\pipe\\a", null)]
    [InlineData("C:\\a.png", null)]
    [InlineData("C:a.png", null)]
    [InlineData("%43%3A/a.png", null)]
    [InlineData("file:///C:/a.png", null)]
    [InlineData("file://server/share/a.png", null)]
    [InlineData("https://x.y/a.png", null)]
    [InlineData("data:image/png;base64,AAAA", null)]
    [InlineData("nul", null)]
    [InlineData("x/COM1.png", null)]
    [InlineData("a.png:stream", null)]
    [InlineData("a\u0000.png", null)]
    [InlineData("", null)]
    [InlineData("#x", null)]
    public void Only_relative_paths(string reference, string? expected) =>
        Assert.Equal(expected, RelativeReference.Resolve("C:\\docs\\sub\\page.md", reference));

    [Theory]
    [InlineData("..\\C#\\a%20b.csproj", "C:\\docs\\C#\\a%20b.csproj")]
    [InlineData("a b/c.csproj", "C:\\docs\\sub\\a b\\c.csproj")]
    [InlineData("\\\\server\\share\\a.csproj", null)]
    [InlineData("//server/share/a.csproj", null)]
    [InlineData("C:\\docs\\a.csproj", null)]
    [InlineData("\\docs\\a.csproj", null)]
    [InlineData("sub\\NUL.csproj", null)]
    [InlineData("a.csproj:stream", null)]
    [InlineData("", null)]
    public void Plain_paths(string path, string? expected) => Assert.Equal(expected, RelativeReference.ResolvePath("C:\\docs\\sub\\all.slnx", path));

    [Fact]
    public void Nothing_leaves_a_network_share()
    {
        // Only calculates, so that no server is asked.
        const string page = "\\\\server\\share\\docs\\page.md";

        Assert.Equal("\\\\server\\share\\docs\\a.png", RelativeReference.Locate(page, "a.png"));
        Assert.Equal("\\\\server\\share\\other\\a.png", RelativeReference.Locate(page, "..\\..\\..\\..\\other\\a.png"));
    }

    [Fact]
    public async Task Links_to_other_places_are_not_followed()
    {
        var outside = Directory.CreateTempSubdirectory("fex-test-").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(outside, "a.png"), Png(20, 10));

            // Unlike symbolic links, these can be made by every user.
            using (var process = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", Path.Combine(_folder, "linked"), outside])
            {
                CreateNoWindow = true, RedirectStandardOutput = true,
            })!)
                await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(File.Exists(PathOf("linked/a.png")));

            Assert.Equal("p({MissingPicture:A})", await Read("![A](linked/a.png)"));
            Assert.Null(RelativeReference.ResolvePath(PathOf("all.slnx"), "linked\\a.png"));

            // The user has opened this folder, so what is in it counts as being beside the page.
            var page = Path.Combine(_folder, "linked", "page.md");
            Assert.Equal(Path.Combine(_folder, "linked", "a.png"), RelativeReference.Resolve(page, "a.png"));
        }
        finally
        {
            Directory.Delete(Path.Combine(_folder, "linked"));
            Directory.Delete(outside, recursive: true);
        }
    }

    /// <summary>Everything stays on this computer: a marker file that nobody can open, and a local listener.</summary>
    [Fact]
    public async Task Refused_pictures_are_never_opened()
    {
        var marker = PathOf("marker.png");
        File.WriteAllBytes(marker, Png(20, 10));
        using var lockedFile = File.Open(marker, FileMode.Open, FileAccess.Read, FileShare.None);
        var touched = new ConcurrentQueue<string>();
        void OnException(object? sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
        {
            // Other tests in this process have files of their own.
            if (e.Exception is IOException or UnauthorizedAccessException
                && e.Exception.Message.Contains(Path.Combine(_folder, "marker"), StringComparison.OrdinalIgnoreCase))
                touched.Enqueue("file");
        }

        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var connection = listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken).AsTask();
        AppDomain.CurrentDomain.FirstChanceException += OnException;
        try
        {
            var share = $"\\\\localhost\\{marker[0]}$\\{marker[3..]}";
            foreach (var address in new[]
            {
                $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/marker.png", marker, marker.Replace('\\', '/'),
                new Uri(marker).AbsoluteUri, share, share.Replace('\\', '/'), Uri.EscapeDataString(share), "\\\\?\\" + marker, marker[2..],
            })
            {
                Assert.Equal((address, "p({MissingPicture:A})"), (address, await Read($"<img alt=\"A\" src=\"{address}\">")));
                await Read($"![A](<{address}>)");
                Assert.Equal((address, 0), (address, touched.Count));
            }

            // Without this, the checks above would prove nothing.
            await Read("![A](marker.png)");
            Assert.NotEmpty(touched);
            Assert.False(connection.IsCompleted);
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= OnException;
        }
    }

    [Fact]
    public async Task Cancellation()
    {
        File.WriteAllText(PathOf("page.md"), "a");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new MarkdownPreviewPlugin().CreatePreview(
            new PreviewRequest(PathOf("page.md"), 100, 100, 1, false), new CancellationToken(true)));
    }

    [Fact]
    public async Task Every_block_survives_the_conversion_to_bytes()
    {
        File.WriteAllBytes(PathOf("a.png"), Png(20, 10));

        var page = await Page("# a\n\nb\n\n- c\n\n> d\n\n```cs\nreturn;\n```\n\n| e |\n|---|\n| f |\n\n![g](a.png)\n\n---\n");

        // The comparison itself happens for every page. This makes sure that no type is forgotten.
        Assert.Equal(
            typeof(DocumentBlock).GetNestedTypes().Select(t => t.Name).Order(), page.Blocks.Select(b => b.GetType().Name).Distinct().Order());
    }
}
