using System.Text;
using System.Xml;

namespace Fex.Spikes.Previews;

/// <summary>
/// Copies a drawing without anything that leads out of it, and refuses what would overflow the stack or never end. The library
/// gets only the copy.
/// </summary>
internal static class Cleaning
{
    private const int MaxDepth = 100, MaxElements = 200_000;

    private static readonly HashSet<string> Dropped = ["font-face-uri", "script", "foreignObject", "cursor", "color-profile", "tref"];

    /// <summary>Null if the drawing is refused.</summary>
    public static string? Clean(string svg)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null, MaxCharactersFromEntities = 1_000_000 };
        var text = new StringBuilder();
        var graph = new Dictionary<string, (long Elements, List<string> References)>();
        var ids = new List<(string Id, int Depth)>();
        var isInStyle = false;
        using (var reader = XmlReader.Create(new StringReader(svg), settings))
        using (var writer = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true }))
        {
            graph[""] = (0, []);
            var more = reader.Read();
            while (more)
            {
                if (reader.Depth > MaxDepth)
                    return null;
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element when Dropped.Contains(reader.LocalName):
                        reader.Skip();
                        continue;
                    case XmlNodeType.Element:
                        while (ids.Count > 0 && ids[^1].Depth >= reader.Depth)
                            ids.RemoveAt(ids.Count - 1);
                        if (reader.GetAttribute("id") is { Length: > 0 } id && graph.TryAdd(id, (0, [])))
                            ids.Add((id, reader.Depth));
                        isInStyle = reader.LocalName == "style" && !reader.IsEmptyElement;
                        WriteElement(reader, writer, Add);
                        Add(null);
                        break;
                    case XmlNodeType.EndElement:
                        isInStyle = false;
                        writer.WriteFullEndElement();
                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace:
                        var content = isInStyle ? CleanStyle(reader.Value) : reader.Value;
                        if (content is null)
                            return null;
                        if (writer.WriteState != WriteState.Start && writer.WriteState != WriteState.Prolog)
                            writer.WriteString(content);
                        break;
                }

                more = reader.Read();
            }
        }

        return Measure(graph) ? text.ToString() : null;

        // Counts for every element around it, because a reference to any of them draws this one too.
        void Add(string? reference)
        {
            foreach (var name in ids.Select(i => i.Id).Append(""))
            {
                var (elements, references) = graph[name];
                if (reference is null)
                    graph[name] = (elements + 1, references);
                else
                    references.Add(reference);
            }
        }
    }

    private static void WriteElement(XmlReader reader, XmlWriter writer, Action<string> addReference)
    {
        var isEmpty = reader.IsEmptyElement;
        writer.WriteStartElement(reader.Prefix, reader.LocalName, reader.NamespaceURI);
        while (reader.MoveToNextAttribute())
        {
            var value = reader.Value.Trim();
            if (reader.LocalName == "base" || reader.LocalName.StartsWith("on", StringComparison.Ordinal))
                continue;
            if (reader.LocalName is "href" or "src")
            {
                if (value.StartsWith('#'))
                    addReference(value[1..]);
                else if (!IsPicture(value))
                    continue;
            }
            else if (reader.Prefix != "xmlns" && reader.Name != "xmlns")
            {
                if (!OnlyOwnReferences(value, addReference))
                    continue;
            }

            writer.WriteAttributeString(reader.Prefix, reader.LocalName, reader.NamespaceURI, reader.Value);
        }

        reader.MoveToElement();
        if (isEmpty)
            writer.WriteEndElement();
    }

    /// <summary>Embedded pixels only. An embedded drawing would need the same treatment again.</summary>
    private static bool IsPicture(string value) =>
        new[] { "png", "jpeg", "jpg", "gif", "webp" }.Any(t => value.StartsWith($"data:image/{t}", StringComparison.OrdinalIgnoreCase));

    /// <summary>False if the text has a url(...) that leads out of the file.</summary>
    private static bool OnlyOwnReferences(string value, Action<string> addReference)
    {
        // An escape could hide the word.
        if (value.Contains('\\') || value.Contains("@import", StringComparison.OrdinalIgnoreCase))
            return false;
        for (var at = 0; (at = value.IndexOf("url(", at, StringComparison.OrdinalIgnoreCase)) >= 0;)
        {
            at += 4;
            var end = value.IndexOf(')', at);
            var target = (end < 0 ? value[at..] : value[at..end]).Trim(' ', '"', '\'', '\t', '\r', '\n');
            if (!target.StartsWith('#'))
                return false;
            addReference(target[1..]);
        }

        return true;
    }

    /// <summary>Style sheets apply to unknown elements, so references in them cannot be followed. They are left out.</summary>
    private static string? CleanStyle(string style)
    {
        var parts = new StringBuilder();
        foreach (var rule in style.Split('}'))
        {
            if (rule.Contains('\\') || rule.Contains("@import", StringComparison.OrdinalIgnoreCase) || rule.Contains("@font-face", StringComparison.OrdinalIgnoreCase))
                continue;
            var brace = rule.IndexOf('{');
            if (brace < 0)
            {
                if (rule.Trim().Length > 0)
                    parts.Append(rule);
                continue;
            }

            // A gradient has no further elements to follow, so only what repeats whole drawings is left out.
            var declarations = rule[(brace + 1)..].Split(';').Where(d => !d.Contains("url(", StringComparison.OrdinalIgnoreCase) || IsPaint(d));
            parts.Append(rule[..(brace + 1)]).Append(string.Join(';', declarations)).Append('}');
        }

        return parts.ToString();
    }

    private static bool IsPaint(string declaration) =>
        declaration.TrimStart().StartsWith("fill:", StringComparison.OrdinalIgnoreCase) | declaration.TrimStart().StartsWith("stroke:", StringComparison.OrdinalIgnoreCase)
        && OnlyOwnReferences(declaration, _ => { });

    /// <summary>Whether everything stays small when each reference is replaced by what it leads to.</summary>
    private static bool Measure(Dictionary<string, (long Elements, List<string> References)> graph)
    {
        var known = new Dictionary<string, (long Elements, int Depth)>();
        return Visit("", 0).Elements <= MaxElements && known.Values.All(k => k.Depth <= MaxDepth);

        (long Elements, int Depth) Visit(string name, int level)
        {
            if (known.TryGetValue(name, out var value))
                return value;
            if (level > MaxDepth)
                return (long.MaxValue / 4, level);
            if (!graph.TryGetValue(name, out var node))
                return (0, 0);

            // A circle ends here. The library ends it as well.
            known[name] = (0, 0);
            var (elements, depth) = (node.Elements, 0);
            foreach (var reference in node.References)
            {
                var (more, below) = Visit(reference, level + 1);
                elements = Math.Min(long.MaxValue / 4, elements + more);
                depth = Math.Max(depth, below + 1);
            }

            return known[name] = (elements, depth);
        }
    }
}
