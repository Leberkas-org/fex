using System.Text;
using TextMateSharp.Grammars;
using TextMateSharp.Registry;

namespace Fex.Spikes.Previews;

internal static class Colors
{
    public static readonly string CSharp = Repeat("""
        /// <summary>Counts things.</summary>
        public sealed class Counter<T>(string name, int start = 42) : IDisposable where T : struct
        {
            // A comment with "text" in it.
            private readonly Dictionary<string, List<T?>> _items = new(StringComparer.Ordinal);

            public async Task<int> Count(IEnumerable<T> items, CancellationToken cancellation)
            {
                foreach (var item in items.Where(i => !i.Equals(default(T))))
                    if (_items.TryGetValue($"{name}: {item}", out var list) && list.Count > 0x1F)
                        return await Task.FromResult(start + 1.5e3 > 7 ? 'x' : @"C:\temp".Length);
                return 0;
            }
        }

        """);

    public static readonly string Go = Repeat("""
        // Count returns the number of items.
        func (c *Counter) Count(items []string, limit int) (int, error) {
        	total := 0
        	for _, item := range items {
        		if len(item) > limit && item != "none" {
        			total += 42
        		} else if err := c.check(item); err != nil {
        			return 0, fmt.Errorf("item %q: %w", item, err)
        		}
        	}
        	return total, nil
        }

        """);

    private static string Repeat(string text)
    {
        var all = new StringBuilder();
        while (all.Length < 32 * 1024)
            all.Append(text);
        return all.ToString(0, 32 * 1024);
    }

    public sealed record Span(int Start, int Length, string Scope);

    public static List<Span> Color(IGrammar grammar, string text)
    {
        var spans = new List<Span>();
        IStateStack? state = null;
        var at = 0;
        foreach (var line in text.Split('\n'))
        {
            var result = grammar.TokenizeLine(line, state, TimeSpan.FromMilliseconds(200));
            state = result.RuleStack;
            foreach (var token in result.Tokens)
            {
                var (start, end) = (Math.Min(token.StartIndex, line.Length), Math.Min(token.EndIndex, line.Length));
                if (token.Scopes.Count > 1 && end > start)
                    spans.Add(new Span(at + start, end - start, token.Scopes[^1]));
            }

            at += line.Length + 1;
        }

        return spans;
    }

    /// <summary>As the contract would have it: a few kinds, neighbours joined, everything else without a color.</summary>
    public static List<Span> Simplify(List<Span> spans)
    {
        var result = new List<Span>();
        foreach (var span in spans)
        {
            var kind = KindOf(span.Scope);
            if (kind is null)
                continue;
            if (result.Count > 0 && result[^1] is var last && last.Scope == kind && last.Start + last.Length == span.Start)
                result[^1] = last with { Length = last.Length + span.Length };
            else
                result.Add(span with { Scope = kind });
        }

        return result;
    }

    private static string? KindOf(string scope) => scope.Split('.') switch
    {
        ["comment", ..] or ["punctuation", "definition", "comment", ..] => "comment",
        ["string", ..] or ["punctuation", "definition", "string", ..] => "string",
        ["constant", "numeric", ..] => "number",
        ["keyword", "operator", ..] => null,
        ["keyword", ..] or ["storage", ..] or ["constant", "language", ..] => "keyword",
        ["entity", "name", "function", ..] => "function",
        ["entity", "name", "type", ..] or ["support", "type" or "class", ..] => "type",
        _ => null,
    };

    public static void Run(string folder)
    {
        RegistryOptions options = null!;
        Registry registry = null!;
        Console.WriteLine($"       registry: {Report.Time(() => registry = new Registry(options = new RegistryOptions(ThemeName.DarkPlus))):0} ms");

        // The large ones first, while nothing is loaded and no code has been used before.
        foreach (var (name, extension, text) in new[] { ("C#", ".cs", CSharp), ("Go", ".go", Go) })
        {
            IGrammar grammar = null!;
            var load = Report.Time(() => grammar = registry.LoadGrammar(options.GetScopeByExtension(extension)));
            List<Span> spans = [];
            var first = Report.Time(() => spans = Color(grammar, text));
            var later = Enumerable.Range(0, 10).Select(_ => Report.Time(() => Color(grammar, text))).ToList();
            Report.That($"{name}: {spans.Count} spans of {spans.Select(s => s.Scope).Distinct().Count()} kinds", Kinds(spans).Count == 4);
            Console.WriteLine($"       grammar {load:0} ms, first 32K characters {first:0} ms, later ones: {Report.Range(later)}");
        }

        (string Name, string Extension, string Text)[] languages =
        [
            ("F#", ".fs", "// c\nlet x = 5\nlet s = \"t\""), ("Rust", ".rs", "// c\nfn main() { let x = 5; let s = \"t\"; }"),
            ("Python", ".py", "# c\ndef f():\n    return 5 + len(\"t\")"), ("Java", ".java", "// c\npublic class A { int x = 5; String s = \"t\"; }"),
            ("JavaScript", ".js", "// c\nconst x = 5; const s = \"t\";"), ("TypeScript", ".ts", "// c\nconst x: number = 5; const s = \"t\";"),
            ("JSX", ".jsx", "// c\nconst x = 5; const s = \"t\";"), ("TSX", ".tsx", "// c\nconst x = 5; const s = \"t\";"),
            ("C", ".c", "// c\nint main() { return 5; char* s = \"t\"; }"), ("C++", ".cpp", "// c\nclass A { int x = 5; std::string s = \"t\"; };"),
            ("PHP", ".php", "<?php\n// c\nfunction f() { return 5 . \"t\"; }"), ("Ruby", ".rb", "# c\ndef f\n  return 5, \"t\"\nend"),
            ("Swift", ".swift", "// c\nfunc f() {\n  let x = 5\n  let s = \"t\"\n  return\n}\n"), ("Swift class", ".swift", "import Foundation\n\nclass A {\n  var x: Int = 5 // c\n  let s: String = \"t\"\n}\n"), ("SQL", ".sql", "-- c\nSELECT 5, 't' FROM a"),
            ("Shell", ".sh", "# c\nif [ 5 -gt 3 ]; then echo \"t\"; fi"), ("PowerShell", ".ps1", "# c\nif ($x -eq 5) { return \"t\" }"),
            ("HTML", ".html", "<!-- c -->\n<a href=\"t\">x</a>"), ("CSS", ".css", "/* c */\na { width: 5px; content: \"t\"; }"),
            ("JSON", ".json", "{ \"a\": 5, \"b\": \"t\", \"c\": true }"), ("YAML", ".yaml", "# c\na: 5\nb: \"t\""),
            ("XML", ".xml", "<!-- c -->\n<a b=\"t\">x</a>"), ("Dockerfile", ".dockerfile", "# c\nFROM a\nRUN echo \"t\""),
            ("Makefile", ".mk", "# c\nall: a\n\techo \"t\"\nifeq (1,1)\nendif"), ("Batch", ".bat", "REM c\nif 5==5 echo \"t\""), ("INI", ".ini", "; c\n[a]\nb=\"t\""),
            ("Markdown", ".md", "# c\n`t`"), ("Razor", ".cshtml", "<a href=\"t\">@Model</a>"), ("SCSS", ".scss", "// c\na { width: 5px; }"),
            ("TOML", ".toml", "a = 5"), ("Kotlin", ".kt", "val x = 5"),
        ];
        foreach (var (name, extension, text) in languages)
        {
            var scope = options.GetScopeByExtension(extension);
            List<Span> spans = [];
            var time = Report.Time(() =>
            {
                if (scope is not null && registry.LoadGrammar(scope) is { } grammar)
                    spans = Color(grammar, text);
            });
            Console.WriteLine($"       {name,-11} {scope ?? "no grammar for " + extension,-22} {time,4:0} ms  {string.Join(' ', Kinds(spans))}");
        }

        var csharp = registry.LoadGrammar("source.cs");
        var line = string.Concat(Enumerable.Repeat("var x = new[] { 1, \"two\", 'c' }; ", 1000));
        Console.WriteLine($"       one line of {line.Length} characters, limit 200 ms: {Report.Time(() => Color(csharp, line)):0} ms");
        File.WriteAllLines(Path.Combine(folder, "scopes.txt"), Color(csharp, CSharp).Select(s => s.Scope).Distinct().Order(StringComparer.Ordinal));
    }

    private static List<string> Kinds(List<Span> spans) =>
        [.. new[] { "keyword", "string", "constant.numeric", "comment" }.Where(k => spans.Any(s => s.Scope.StartsWith(k, StringComparison.Ordinal)
            || k == "keyword" && s.Scope.StartsWith("storage", StringComparison.Ordinal) || k == "string" && s.Scope.StartsWith("punctuation.definition.string", StringComparison.Ordinal)))];
}
