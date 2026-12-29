using System.Net;
using System.Text;

namespace Fex.Previews.BuiltIn;

/// <summary>
/// Finds the text and the pictures of HTML in a document. Nothing else of it is interpreted.
/// </summary>
internal static class HtmlText
{
    internal enum PartKind
    {
        Text,
        LineBreak,

        /// <summary>What follows is not in the same paragraph.</summary>
        Separation,
        Picture,
    }

    /// <param name="Text">Of a picture: its description.</param>
    internal sealed record Part(PartKind Kind, string Text = "", string Source = "", double? Width = null);

    private static readonly HashSet<string> Hidden = new(["script", "style", "title", "template", "noscript"], StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> Inline = new(
        ["a", "b", "i", "u", "s", "em", "strong", "code", "kbd", "sub", "sup", "span", "font", "small", "big", "mark", "del", "ins", "abbr",
            "picture", "source", "q", "cite", "var", "samp", "tt", "strike"], StringComparer.OrdinalIgnoreCase);

    public static List<Part> Read(string html)
    {
        var parts = new List<Part>();
        for (var at = 0; at < html.Length;)
        {
            var next = html.IndexOf('<', at);
            if (next != at)
            {
                parts.Add(new Part(PartKind.Text, Decode(next < 0 ? html[at..] : html[at..next])));
                if (next < 0)
                    break;
                at = next;
            }

            if (string.CompareOrdinal(html, at, "<!--", 0, 4) == 0)
            {
                at = After(html, "-->", at + 4);
                continue;
            }

            var tag = ReadTag(html, at, out var end);
            if (tag is null)
            {
                parts.Add(new Part(PartKind.Text, "<"));
                at++;
                continue;
            }

            at = end;
            if (tag.Name.Length == 0)
                continue;
            if (Hidden.Contains(tag.Name))
            {
                if (!tag.IsEnd)
                    at = After(html, ">", After(html, "</" + tag.Name, at));
            }
            else if (ToPart(tag) is { } part)
            {
                parts.Add(part);
            }
        }

        return parts;
    }

    private static int After(string html, string text, int from)
    {
        var at = from > html.Length ? -1 : html.IndexOf(text, from, StringComparison.OrdinalIgnoreCase);
        return at < 0 ? html.Length : at + text.Length;
    }

    /// <summary>Whether everything up to the end of the element is to be left out.</summary>
    public static bool IsHidden(Tag tag) => Hidden.Contains(tag.Name);

    public static Part? ToPart(Tag tag) => tag switch
    {
        { Name: "br" } => new Part(PartKind.LineBreak),
        { Name: "img", IsEnd: false } => new Part(
            PartKind.Picture, tag["alt"] ?? "", tag["src"] ?? "",
            double.TryParse(tag["width"]?.Replace("px", ""), System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture, out var width) && width is > 0 and < 10_000 ? width : null),
        _ when Inline.Contains(tag.Name) => null,
        _ => new Part(PartKind.Separation),
    };

    /// <param name="Name">In lower case. Empty for declarations and instructions.</param>
    internal sealed record Tag(string Name, bool IsEnd, IReadOnlyDictionary<string, string> Attributes)
    {
        public string? this[string name] => Attributes.GetValueOrDefault(name);
    }

    /// <summary>Null if there is no tag at this place.</summary>
    public static Tag? ReadTag(string html, int start, out int end)
    {
        end = start;
        var at = start + 1;
        if (at >= html.Length || html[start] != '<')
            return null;
        var isEnd = html[at] == '/';
        if (isEnd)
            at++;
        var isTag = at < html.Length && char.IsAsciiLetter(html[at]);
        if (!isTag && !(at < html.Length && html[at] is '!' or '?'))
            return null;
        var name = new StringBuilder();
        while (at < html.Length && (char.IsAsciiLetterOrDigit(html[at]) || html[at] is '-' or ':'))
            name.Append(char.ToLowerInvariant(html[at++]));
        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (at < html.Length && html[at] != '>')
        {
            var from = at;
            while (at < html.Length && html[at] is not ('=' or '>' or '/') && !char.IsWhiteSpace(html[at]))
                at++;
            if (at == from)
            {
                // Something between attributes.
                at++;
                continue;
            }

            var key = html[from..at];
            while (at < html.Length && char.IsWhiteSpace(html[at]))
                at++;
            if (at >= html.Length || html[at] != '=')
                continue;
            at++;
            while (at < html.Length && char.IsWhiteSpace(html[at]))
                at++;
            if (at >= html.Length)
                break;
            var quote = html[at] is '"' or '\'' ? html[at++] : ' ';
            from = at;
            while (at < html.Length && (quote == ' ' ? !char.IsWhiteSpace(html[at]) && html[at] != '>' : html[at] != quote))
                at++;
            attributes.TryAdd(key, WebUtility.HtmlDecode(html[from..at]));
            if (quote != ' ' && at < html.Length)
                at++;
        }

        // Without an end, this is just a character.
        if (at >= html.Length)
            return null;
        end = at + 1;
        return new Tag(name.ToString(), isEnd, attributes);
    }

    /// <summary>Line ends in HTML are only spaces.</summary>
    private static string Decode(string text)
    {
        var result = new StringBuilder();
        foreach (var c in text)
        {
            if (!char.IsWhiteSpace(c) || c == '\u00A0')
                result.Append(c);
            else if (result.Length == 0 || result[^1] != ' ')
                result.Append(' ');
        }

        return WebUtility.HtmlDecode(result.ToString());
    }
}
