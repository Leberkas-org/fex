using System.Diagnostics;
using Fex.Previews.BuiltIn;

namespace Fex.Previews.Tests;

public sealed class SyntaxTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("fex-test-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private async Task<PreviewResult.Text> Preview(string name, string text)
    {
        var path = Path.Combine(_folder, name);
        await File.WriteAllTextAsync(path, text);
        var request = new PreviewRequest(path, 400, 400, 1, false);

        // Many tests at once can make a language load slowly.
        var plugin = new TextPreviewPlugin { ColorBudget = TimeSpan.FromSeconds(20) };
        var direct = await plugin.CreatePreview(request, CancellationToken.None);
        var wrapped = await new SerializingPlugin(plugin).CreatePreview(request, CancellationToken.None);
        Assert.Equal(SerializingPlugin.Write(direct).Bytes, SerializingPlugin.Write(wrapped).Bytes);
        var result = Assert.IsType<PreviewResult.Text>(wrapped);
        Assert.Equal(text.Length > TextPreviewPlugin.MaxCharacters ? text[..TextPreviewPlugin.MaxCharacters] : text, result.Content);

        // Sorted, without overlaps, and within the text.
        var at = 0;
        foreach (var span in result.Spans ?? [])
        {
            Assert.True(span.Start >= at && span.Length > 0);
            at = span.Start + span.Length;
        }

        Assert.True(at <= result.Content.Length);
        return result;
    }

    /// <summary>Which style each of the words has. The first occurrence counts.</summary>
    private static string Styles(PreviewResult.Text text, params string[] words) => string.Join(' ', words.Select(w =>
    {
        var at = text.Content.IndexOf(w, StringComparison.Ordinal);
        Assert.True(at >= 0, w);
        var span = (text.Spans ?? []).FirstOrDefault(s => s.Start <= at && s.Start + s.Length >= at + w.Length);
        return span.Length == 0 ? "-" : span.Style.ToString();
    }));

    public static TheoryData<string, string, string> Sources => new()
    {
        // The words are always a keyword, a text, a number and a comment.
        { "a.cs", "// note\nreturn \"text\" + 42;", "return" },
        { "a.fs", "// note\nlet s = \"text\" + 42", "let" },
        { "a.go", "// note\nfunc f() { return \"text\", 42 }", "func" },
        { "a.rs", "// note\nfn main() { let x = 42; let s = \"text\"; }", "fn" },
        { "a.py", "# note\ndef f():\n    return 42 + len(\"text\")", "return" },
        { "a.java", "// note\npublic class A { int x = 42; String s = \"text\"; }", "public" },
        { "a.js", "// note\nconst x = 42, s = \"text\";", "const" },
        { "a.mjs", "// note\nconst x = 42, s = \"text\";", "const" },
        { "a.jsx", "// note\nconst x = 42, s = \"text\";", "const" },
        { "a.ts", "// note\nconst x: number = 42, s = \"text\";", "const" },
        { "a.tsx", "// note\nconst x: number = 42, s = \"text\";", "const" },
        { "a.c", "// note\nint main() { char* s = \"text\"; return 42; }", "return" },
        { "a.h", "// note\nint main() { char* s = \"text\"; return 42; }", "return" },
        { "a.cpp", "// note\nclass A { int x = 42; std::string s = \"text\"; };", "class" },
        { "a.php", "<?php\n// note\nfunction f() { return 42 . \"text\"; }", "return" },
        { "a.rb", "# note\ndef f\n  return 42, \"text\"\nend", "return" },
        { "a.swift", "// note\nclass A {\n  var x: Int = 42\n  let s: String = \"text\"\n}", "var" },
        { "a.sql", "-- note\nSELECT 42, 'text' FROM a", "SELECT" },
        { "a.sh", "# note\nif [ $x -gt 42 ]; then echo \"text\"; fi", "if" },
        { "a.ps1", "# note\nif ($x -eq 42) { return \"text\" }", "if" },
        { "a.psm1", "# note\nif ($x -eq 42) { return \"text\" }", "if" },
    };

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task Source_code(string name, string text, string keyword)
    {
        var result = await Preview(name, text);

        // The grammar for shells does not report numbers.
        var number = name == "a.sh" ? "-" : "Number";
        Assert.Equal($"Keyword String {number} Comment", Styles(result, keyword, "text", "42", "note"));
    }

    [Theory]
    [InlineData("a.html", "<!-- note -->\n<div class=\"text\">x</div>", "Comment Tag Attribute String", "note", "div", "class", "text")]
    [InlineData("a.xml", "<!-- note -->\n<div class=\"text\">x</div>", "Comment Tag Attribute String", "note", "div", "class", "text")]
    [InlineData("a.csproj", "<div class=\"text\">x</div>", "Tag Attribute String", "div", "class", "text")]
    [InlineData("a.props", "<div class=\"text\">x</div>", "Tag Attribute String", "div", "class", "text")]
    [InlineData("a.xaml", "<div class=\"text\">x</div>", "Tag Attribute String", "div", "class", "text")]
    [InlineData("a.axaml", "<div class=\"text\">x</div>", "Tag Attribute String", "div", "class", "text")]
    [InlineData("a.css", "/* note */\ndiv { width: 42px; content: \"text\"; }", "Comment Tag Attribute Number String", "note", "div", "width", "42px", "text")]
    [InlineData("a.json", "{ \"name\": 42, \"b\": \"text\", \"c\": true }", "Attribute Number String Keyword", "name", "42", "text", "true")]
    [InlineData("a.yaml", "# note\nname: 42\nb: \"text\"", "Comment Tag Number String", "note", "name", "42", "text")]
    [InlineData("Dockerfile", "# note\nFROM base\nRUN echo \"text\"", "Comment Keyword Keyword String", "note", "FROM", "RUN", "text")]
    [InlineData("dockerfile", "FROM base", "Keyword", "FROM")]
    [InlineData("Makefile", "# note\nifeq (1,1)\nall: base\n\techo x\nendif", "Comment Keyword Function", "note", "ifeq", "all")]
    [InlineData("a.cs", "class Name { void Run() => Call($\"text{value}\"); }", "Keyword Type Function Function String -", "class", "Name", "Run", "Call", "text", "value")]
    public async Task Other_parts(string name, string text, string styles, params string[] words) =>
        Assert.Equal(styles, Styles(await Preview(name, text), words));

    [Theory]
    [InlineData("a.txt")]
    [InlineData("a.toml")]
    [InlineData("a.log")]
    [InlineData("LICENSE")]
    [InlineData("a.cs")]
    public async Task Nothing_to_color(string name) => Assert.Null((await Preview(name, "a = b")).Spans);

    [Fact]
    public async Task Windows_line_ends()
    {
        var result = await Preview("a.cs", "// note\r\n/* one\r\ntwo */ return 42;\r\n");

        Assert.Equal("Comment Comment Comment Keyword Number", Styles(result, "note", "one", "two", "return", "42"));
    }

    [Theory]
    [InlineData("csharp", "source.cs")]
    [InlineData("C#", "source.cs")]
    [InlineData("cs", "source.cs")]
    [InlineData("js", "source.js")]
    [InlineData("TypeScript", "source.ts")]
    [InlineData("bash", "source.shell")]
    [InlineData("shell", "source.shell")]
    [InlineData("golang", "source.go")]
    [InlineData("yml", "source.yaml")]
    [InlineData("c", "source.c")]
    [InlineData("unknown", null)]
    [InlineData("", null)]
    public void Names_in_documents(string name, string? scope) => Assert.Equal(scope, SyntaxHighlighter.Find(name)?.Scope);

    private static string LongSource()
    {
        const string text = "    if (items.TryGetValue($\"{name}: {item}\", out var list) && list.Count > 0x1F) return 1.5; // note\n";
        return string.Concat(Enumerable.Repeat(text, 1000));
    }

    [Fact]
    public async Task Long_file_is_colored_to_its_shown_end()
    {
        var result = await Preview("a.cs", LongSource());

        Assert.True(result.IsShortened);
        Assert.True(result.Spans![^1].Start > TextPreviewPlugin.MaxCharacters - 200);
    }

    [Fact]
    public async Task One_very_long_line_ends_in_time()
    {
        var path = Path.Combine(_folder, "a.js");
        await File.WriteAllTextAsync(path, string.Concat(Enumerable.Repeat("var x=[1,\"two\",'c'];", 5000)));
        var watch = Stopwatch.StartNew();

        var result = await new TextPreviewPlugin().CreatePreview(new PreviewRequest(path, 400, 400, 1, false), CancellationToken.None);

        Assert.Equal(TextPreviewPlugin.MaxCharacters, Assert.IsType<PreviewResult.Text>(result).Content.Length);
        Assert.True(watch.Elapsed < 2 * SyntaxHighlighter.Budget, $"{watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task Several_at_once()
    {
        var csharp = SyntaxHighlighter.Find("cs")!;
        var go = SyntaxHighlighter.Find("go")!;
        var expected = (await SyntaxHighlighter.Color("return 42; // a", csharp, CancellationToken.None, TimeSpan.FromSeconds(20)))!;

        var results = await Task.WhenAll(Enumerable.Range(0, 40).Select(i => Task.Run(() => SyntaxHighlighter.Color(
            "return 42; // a", i % 2 == 0 ? csharp : go, CancellationToken.None, TimeSpan.FromSeconds(20)))));

        Assert.All(results, r => Assert.Equal(expected, r));
    }

    [Fact]
    public async Task Used_up_budget_gives_no_colors_and_does_not_block_the_next_one()
    {
        var language = SyntaxHighlighter.Find("cs")!;

        Assert.Null(await SyntaxHighlighter.Color(LongSource(), language, CancellationToken.None, TimeSpan.FromMilliseconds(1)));
        Assert.Null(await SyntaxHighlighter.Color(LongSource(), language, CancellationToken.None, TimeSpan.Zero));

        Assert.NotNull(await SyntaxHighlighter.Color("return 42;", language, CancellationToken.None, TimeSpan.FromSeconds(20)));
    }

    [Fact]
    public async Task Cancellation()
    {
        var language = SyntaxHighlighter.Find("cs")!;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => SyntaxHighlighter.Color("return 42;", language, new CancellationToken(true), TimeSpan.FromSeconds(20)));

        using var source = new CancellationTokenSource();
        var running = SyntaxHighlighter.Color(string.Concat(Enumerable.Repeat(LongSource(), 20)), language, source.Token, TimeSpan.FromSeconds(20));
        await source.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);

        Assert.NotNull(await SyntaxHighlighter.Color("return 42;", language, CancellationToken.None, TimeSpan.FromSeconds(20)));
    }
}
