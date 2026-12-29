using System.Collections;
using System.Diagnostics;
using TextMateSharp.Grammars;
using TextMateSharp.Internal.Types;
using TextMateSharp.Registry;
using TextMateSharp.Themes;

namespace Fex.Previews.BuiltIn;

/// <summary>Finds the parts of source code. Which colors they get is up to the app.</summary>
internal static class SyntaxHighlighter
{
    /// <summary>For everything, including loading the language and waiting for other previews.</summary>
    internal static readonly TimeSpan Budget = TimeSpan.FromSeconds(1);

    /// <summary>It is not documented that several threads can use a grammar.</summary>
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>Loading this takes a moment, so it happens with the first preview that needs it and on its thread.</summary>
    private static readonly Lazy<Languages> Known = new(() => new Languages());

    /// <param name="Scope">The name of its grammar.</param>
    internal sealed record Language(string Scope);

    public static Language? ForFile(string path)
    {
        var name = Path.GetFileName(path);
        return name.ToLowerInvariant() switch
        {
            "dockerfile" or "containerfile" => Find("dockerfile"),
            "makefile" or "gnumakefile" => Find("makefile"),
            _ => Path.GetExtension(name) is { Length: > 1 } extension ? Find(extension[1..]) : null,
        };
    }

    /// <param name="name">As written beside code in documents, such as "csharp", "cs" or "C#".</param>
    public static Language? Find(string name) => Known.Value.Find(name);

    /// <summary>Sorted and without overlaps. Null if it took too long or failed: showing the plain text is better than an error.</summary>
    public static async Task<IReadOnlyList<CodeSpan>?> Color(
        string text, Language language, CancellationToken cancellationToken, TimeSpan limit)
    {
        var watch = Stopwatch.StartNew();
        if (!await Gate.WaitAsync(limit, cancellationToken))
            return null;

        // The library can only be stopped between rules. If one hangs, this preview goes on without it, and later ones do
        // not get the gate.
        var work = Task.Run(
            () =>
            {
                try
                {
                    return ColorNow(text, language, watch, limit, cancellationToken);
                }
                finally
                {
                    Gate.Release();
                }
            },
            CancellationToken.None);
        try
        {
            var remaining = limit - watch.Elapsed;
            return await work.WaitAsync(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return null;
        }
    }

    private static List<CodeSpan>? ColorNow(
        string text, Language language, Stopwatch watch, TimeSpan limit, CancellationToken cancellationToken)
    {
        if (Known.Value.Load(language) is not { } grammar)
            return null;
        var spans = new List<CodeSpan>();
        IStateStack? state = null;
        for (var start = 0; start < text.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var remaining = limit - watch.Elapsed;
            if (remaining <= TimeSpan.Zero)
                return null;
            var end = text.IndexOf('\n', start);
            if (end < 0)
                end = text.Length;
            var line = text[start..end].TrimEnd('\r');
            var result = grammar.TokenizeLine(line, state, remaining);

            // The line may be unfinished, and then everything after it could be wrong.
            if (watch.Elapsed >= limit)
                return null;
            state = result.RuleStack;
            foreach (var token in result.Tokens)
            {
                var (from, to) = (Math.Min(token.StartIndex, line.Length), Math.Min(token.EndIndex, line.Length));
                if (to > from && StyleOf(token.Scopes, line.AsSpan(from, to - from)) is { } style)
                    Add(spans, new CodeSpan(start + from, to - from, style));
            }

            start = end + 1;
        }

        return spans;
    }

    private static void Add(List<CodeSpan> spans, CodeSpan span)
    {
        if (spans.Count > 0 && spans[^1] is var last && last.Style == span.Style && last.Start + last.Length == span.Start)
            spans[^1] = last with { Length = last.Length + span.Length };
        else
            spans.Add(span);
    }

    /// <summary>The innermost scope with a known meaning decides.</summary>
    private static CodeStyle? StyleOf(IReadOnlyList<string> scopes, ReadOnlySpan<char> text)
    {
        for (var i = scopes.Count - 1; i > 0; i--)
        {
            var scope = scopes[i];
            bool Is(string name) => scope.StartsWith(name, StringComparison.Ordinal)
                && (scope.Length == name.Length || scope[name.Length] is '.' or '-');

            if (Is("comment") || Is("punctuation.definition.comment"))
                return CodeStyle.Comment;
            if (Is("support.type.property-name") || Is("entity.other.attribute-name") || Is("support.type.vendored.property-name"))
                return CodeStyle.Attribute;
            if (Is("string") || Is("punctuation.definition.string") || Is("constant.character") || Is("constant.regexp"))
                return CodeStyle.String;
            if (Is("constant.numeric") || Is("keyword.other.unit") || Is("constant.other.color"))
                return CodeStyle.Number;

            // Most operators are characters, but some languages have words such as "and" or "new".
            if (Is("keyword.operator"))
                return char.IsLetter(text.Trim() is { Length: > 0 } word ? word[0] : ' ') ? CodeStyle.Keyword : null;

            // Java names all types this way, others only the built-in ones.
            if (Is("storage.type") && char.IsUpper(text[0]) && !scope.Contains("sql", StringComparison.Ordinal))
                return CodeStyle.Type;
            if (Is("keyword") || Is("storage") || Is("constant.language") || Is("variable.language"))
                return CodeStyle.Keyword;
            if (Is("entity.name.tag") || Is("entity.name.section") || Is("punctuation.definition.tag"))
                return CodeStyle.Tag;
            if (Is("entity.name.function") || Is("support.function"))
                return CodeStyle.Function;
            if (Is("entity.name.type") || Is("entity.name.class") || Is("entity.other.inherited-class") || Is("support.type") || Is("support.class"))
                return CodeStyle.Type;

            // Code within a text, and names. What is around them does not apply.
            if (Is("source") || Is("variable") || Is("meta.embedded") || Is("meta.interpolation") || Is("meta.template.expression")
                || Is("punctuation.section.embedded") || Is("punctuation.definition.interpolation"))
                return null;
        }

        return null;
    }

    private sealed class Languages : IRegistryOptions
    {
        /// <summary>What the library does not know by itself.</summary>
        private static readonly Dictionary<string, string> Others = new()
        {
            ["props"] = "xml", ["slnx"] = "xml", ["xaml"] = "xml", ["resx"] = "xml", ["config"] = "xml", ["json5"] = "jsonc",
            ["golang"] = "go", ["py3"] = "python", ["shell"] = "shellscript", ["pwsh"] = "powershell", ["make"] = "makefile",
            ["docker"] = "dockerfile", ["objc"] = "objective-c", ["cs"] = "csharp", ["cxx"] = "cpp",
        };

        private readonly RegistryOptions _options = new(ThemeName.DarkPlus);
        private readonly Dictionary<string, string> _scopes = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, IGrammar?> _grammars = new(StringComparer.Ordinal);
        private readonly Registry _registry;

        public Languages()
        {
            _registry = new Registry(this);

            // Names count before extensions: "c" must not become something else because of a file type.
            var languages = _options.GetAvailableLanguages()
                .Select(l => (Language: l, Scope: _options.GetScopeByLanguageId(l.Id)))

                // Logs are no code, and the longest files there are.
                .Where(l => !string.IsNullOrEmpty(l.Scope) && l.Language.Id != "log")
                .ToList();
            foreach (var (language, scope) in languages)
                _scopes.TryAdd(language.Id, scope);
            foreach (var (language, scope) in languages)
            {
                foreach (var alias in language.Aliases ?? [])
                    _scopes.TryAdd(alias, scope);
            }

            foreach (var (language, scope) in languages)
            {
                foreach (var extension in language.Extensions ?? [])
                    _scopes.TryAdd(extension.TrimStart('.'), scope);
            }

            foreach (var (name, id) in Others)
                _scopes.TryAdd(name, _scopes[id]);
        }

        public Language? Find(string name) => _scopes.TryGetValue(name.Trim(), out var scope) ? new Language(scope) : null;

        public IGrammar? Load(Language language)
        {
            if (!_grammars.TryGetValue(language.Scope, out var grammar))
                _grammars[language.Scope] = grammar = _registry.LoadGrammar(language.Scope);
            return grammar;
        }

        public IRawGrammar GetGrammar(string scopeName)
        {
            var grammar = _options.GetGrammar(scopeName);
            if (grammar is IDictionary<string, object> rules)
                MoveNestedRules(rules);
            return grammar!;
        }

        public ICollection<string>? GetInjections(string scopeName) => _options.GetInjections(scopeName);

        public IRawTheme GetTheme(string scopeName) => _options.GetTheme(scopeName);

        public IRawTheme GetDefaultTheme() => _options.GetDefaultTheme();

        /// <summary>
        /// A rule can have a list of named rules for its own use. The library ignores these, which leaves Swift nearly without
        /// colors. They get a unique name in the list of the whole grammar instead.
        /// </summary>
        private static void MoveNestedRules(IDictionary<string, object> grammar)
        {
            if (!grammar.TryGetValue("repository", out var value) || value is not IDictionary<string, object> all)
                return;
            var none = new Dictionary<string, string>();
            foreach (var (name, rule) in all.ToList())
                Move(rule, none, name);
            foreach (var (key, rule) in grammar.ToList())
            {
                if (key != "repository")
                    Move(rule, none, key);
            }

            void Move(object? node, Dictionary<string, string> names, string path)
            {
                if (node is IDictionary<string, object> rule)
                {
                    if (rule.TryGetValue("repository", out var nested) && nested is IDictionary<string, object> own)
                    {
                        rule.Remove("repository");
                        names = new Dictionary<string, string>(names);
                        foreach (var name in own.Keys)
                            names[name] = $"{path}/{name}";
                        foreach (var (name, child) in own)
                        {
                            all[names[name]] = child;
                            Move(child, names, names[name]);
                        }
                    }

                    if (rule.TryGetValue("include", out var include) && include is string reference && reference.StartsWith('#')
                        && names.TryGetValue(reference[1..], out var moved))
                        rule["include"] = "#" + moved;
                    foreach (var (key, child) in rule.ToList())
                        Move(child, names, $"{path}/{key}");
                }
                else if (node is IEnumerable list and not string)
                {
                    var i = 0;
                    foreach (var child in list)
                        Move(child, names, $"{path}/{i++}");
                }
            }
        }
    }
}
