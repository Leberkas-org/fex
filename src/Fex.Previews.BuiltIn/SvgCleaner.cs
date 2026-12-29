using System.Text;
using System.Xml;
using SkiaSharp;

namespace Fex.Previews.BuiltIn;

/// <summary>
/// Copies a drawing without anything that leads out of the file, and refuses drawings that would overflow the stack or take
/// practically forever. The drawing library protects against neither completely, and an overflow would end the whole app.
/// </summary>
internal sealed class SvgCleaner
{
    /// <summary>Levels and drawn elements, with every reference replaced by what it leads to.</summary>
    internal const int MaxDepth = 100, MaxElements = 200_000;

    private const long MaxPicturePixels = 50_000_000;

    private static readonly HashSet<string> Dropped = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "foreignObject", "font-face-uri", "cursor", "color-profile", "tref", "handler", "listener", "iframe", "audio",
        "video", "link", "animate", "animateColor", "animateMotion", "animateTransform", "set", "mpath", "discard",
    };

    /// <summary>Repeated for every element, or even every point of a line, that uses them.</summary>
    private static readonly HashSet<string> Tiles = ["pattern", "marker"];

    /// <summary>These have no content that could inherit from them, so a reference counts once.</summary>
    private static readonly HashSet<string> Shapes = ["rect", "circle", "ellipse", "line", "polyline", "polygon", "path"];

    private readonly Dictionary<string, Part> _parts = new(StringComparer.Ordinal) { [""] = new Part() };
    private readonly HashSet<string> _gradients = new(StringComparer.Ordinal);
    private readonly HashSet<string> _tiles = new(StringComparer.Ordinal);

    /// <summary>The elements with a name around the current one, starting with the drawing itself.</summary>
    private readonly List<(string Id, int Depth)> _open = [("", 0)];

    /// <summary>Patterns and markers that elements pass on to their content.</summary>
    private readonly HashSet<(string Tile, bool IsPerPoint)> _inherited = [];

    /// <summary>The levels of the elements around the current one that do so.</summary>
    private readonly Stack<int> _passing = new();
    private int _maxPoints = 1;
    private long _picturePixels;

    private SvgCleaner()
    {
    }

    /// <summary>Null if the drawing is refused.</summary>
    /// <exception cref="XmlException">The file is damaged.</exception>
    public static byte[]? Clean(byte[] svg) => new SvgCleaner().Run(svg);

    private static XmlReader Read(byte[] svg) => XmlReader.Create(new MemoryStream(svg), new XmlReaderSettings
    {
        // Drawings of some programs define their namespaces as entities. Nothing outside of the file is resolved.
        DtdProcessing = DtdProcessing.Parse,
        XmlResolver = null,
        MaxCharactersFromEntities = 1_000_000,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    });

    private byte[]? Run(byte[] svg)
    {
        using (var reader = Read(svg))
        {
            while (reader.Read())
            {
                if (reader.Depth > MaxDepth)
                    return null;
                if (reader.NodeType != XmlNodeType.Element || reader.GetAttribute("id") is not { } id)
                    continue;
                if (Tiles.Contains(reader.LocalName))
                    _tiles.Add(id);
                else if (reader.LocalName is "linearGradient" or "radialGradient")
                    _gradients.Add(id);
            }
        }

        var output = new MemoryStream();
        using (var reader = Read(svg))
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new UTF8Encoding(false) }))
        {
            if (!Copy(reader, writer))
                return null;
        }

        return IsSmallEnough() ? output.ToArray() : null;
    }

    private bool Copy(XmlReader reader, XmlWriter writer)
    {
        var isInStyle = false;
        var more = reader.Read();
        while (more)
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element when Dropped.Contains(reader.LocalName):
                    reader.Skip();
                    more = !reader.EOF;
                    continue;
                case XmlNodeType.Element:
                    while (_open.Count > 1 && _open[^1].Depth >= reader.Depth)
                        _open.RemoveAt(_open.Count - 1);
                    while (_passing.TryPeek(out var depth) && depth >= reader.Depth)
                        _passing.Pop();

                    // It would inherit the pattern it may be part of.
                    if (Tiles.Contains(reader.LocalName) && _passing.Any(d => d < reader.Depth))
                        return false;
                    isInStyle = reader.LocalName == "style" && !reader.IsEmptyElement;
                    WriteElement(reader, writer);
                    if (_parts[""].Elements > MaxElements)
                        return false;
                    break;
                case XmlNodeType.EndElement:
                    isInStyle = false;
                    writer.WriteFullEndElement();
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace
                    when reader.Depth > 0:
                    writer.WriteString(isInStyle ? CleanStyleSheet(reader.Value) : reader.Value);
                    break;
            }

            more = reader.Read();
        }

        return true;
    }

    private void WriteElement(XmlReader reader, XmlWriter writer)
    {
        var (element, depth, isEmpty) = (reader.LocalName, reader.Depth, reader.IsEmptyElement);
        if (reader.GetAttribute("id") is { Length: > 0 } id)
        {
            // Two elements with the same name count as one, because it is not known which one is used.
            _parts.TryAdd(id, new Part());
            _open.Add((id, depth));
            if (Tiles.Contains(element))
                _parts[id].IsTile = true;
        }

        foreach (var (name, start) in _open)
        {
            var part = _parts[name];
            part.Elements++;
            part.Depth = Math.Max(part.Depth, depth - start + 1);
        }

        var points = Math.Max(reader.GetAttribute("d")?.Length ?? 0, reader.GetAttribute("points")?.Length ?? 0) / 2 + 1;
        _maxPoints = Math.Max(_maxPoints, points);

        writer.WriteStartElement(reader.Prefix, element, reader.NamespaceURI);
        while (reader.MoveToNextAttribute())
        {
            if (reader is { Prefix: "", LocalName: "style" })
            {
                writer.WriteAttributeString("style", string.Join(';', reader.Value.Split(';')
                    .Where(d => d.IndexOf(':') is > 0 and var at && AreOwn(d[..at], d, element, depth, points))));
            }
            else if (IsAllowed(reader, element, depth, points))
                writer.WriteAttributeString(reader.Prefix, reader.LocalName, reader.NamespaceURI, reader.Value);
        }

        reader.MoveToElement();
        if (isEmpty)
            writer.WriteEndElement();
    }

    private bool IsAllowed(XmlReader reader, string element, int depth, int points)
    {
        var (name, value) = (reader.LocalName, reader.Value.Trim());
        if (reader.Prefix == "xmlns" || reader.Name == "xmlns")
            return true;
        if (name.StartsWith("on", StringComparison.OrdinalIgnoreCase) || (reader.Prefix == "xml" && name is ("base" or "id")))
            return false;
        if (name.Equals("href", StringComparison.OrdinalIgnoreCase) || name.Equals("src", StringComparison.OrdinalIgnoreCase))
        {
            // Links are not drawn.
            if (element == "a")
                return false;
            if (!value.StartsWith('#'))
                return IsPicture(value);

            // A pattern that is based on another one takes its content and does not repeat it.
            return AddReference(value[1..], depth, 1, isBase: Tiles.Contains(element));
        }

        // Draws everything behind an element again, which doubles the work with every use. Browsers do not support it either.
        if (name is "in" or "in2" && value.StartsWith("Background", StringComparison.OrdinalIgnoreCase))
            return false;
        return AreOwn(name, value, element, depth, points);
    }

    /// <summary>False if the value has a reference that leads out of the file.</summary>
    private bool AreOwn(string property, string value, string element, int depth, int points)
    {
        // An escape could hide a reference.
        if (value.Contains('\\') || value.Contains("@import", StringComparison.OrdinalIgnoreCase))
            return false;
        foreach (var target in Targets(value))
        {
            if (!target.StartsWith('#'))
                return false;
            property = property.Trim().ToLowerInvariant();
            var perPoint = property is "marker" or "marker-mid" ? points : 1;
            if (!AddReference(target[1..], depth, perPoint, isBase: false))
                return false;
            if (!Shapes.Contains(element) && _tiles.Contains(target[1..]))
            {
                _inherited.Add((target[1..], property is "marker" or "marker-mid"));
                _passing.Push(depth);
            }
        }

        return true;
    }

    private static IEnumerable<string> Targets(string value)
    {
        for (var at = 0; (at = value.IndexOf("url(", at, StringComparison.OrdinalIgnoreCase)) >= 0;)
        {
            at += 4;
            var end = value.IndexOf(')', at);
            yield return (end < 0 ? value[at..] : value[at..end]).Trim(' ', '"', '\'', '\t', '\r', '\n');
        }
    }

    private bool AddReference(string target, int depth, int times, bool isBase)
    {
        // The library may understand other notations of the same name.
        if (target.AsSpan().IndexOfAny('%', '(', '#') >= 0)
            return false;
        foreach (var (name, start) in _open)
        {
            var references = _parts[name].References;
            var known = references.GetValueOrDefault(target, new Reference(0, 0, true));
            references[target] = new Reference(
                Math.Max(known.Depth, depth - start + 1), known.Times + times, known.IsBase && isBase);
        }

        return true;
    }

    /// <summary>
    /// Pixels inside of the file. An embedded drawing would need the same treatment again, so it is left out.
    /// </summary>
    private bool IsPicture(string value)
    {
        const string marker = ";base64,";
        if (!value.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("data:image/svg", StringComparison.OrdinalIgnoreCase)
            || value.IndexOf(marker, StringComparison.OrdinalIgnoreCase) is not (> 0 and < 100 and var at))
            return false;
        try
        {
            using var data = SKData.CreateCopy(Convert.FromBase64String(value[(at + marker.Length)..]));
            using var codec = SKCodec.Create(data);
            _picturePixels += codec is null ? 0 : (long)codec.Info.Width * codec.Info.Height;
            return codec is not null && _picturePixels <= MaxPicturePixels;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// It is not known which elements a rule applies to, so only references to gradients stay. Those have no content.
    /// </summary>
    private string CleanStyleSheet(string style)
    {
        var result = new StringBuilder();
        foreach (var rule in style.Split('}'))
        {
            if (rule.Contains('\\') || rule.Contains("@import", StringComparison.OrdinalIgnoreCase)
                || rule.Contains("@font-face", StringComparison.OrdinalIgnoreCase))
                continue;
            var brace = rule.IndexOf('{');
            if (brace < 0)
            {
                if (!Targets(rule).Any())
                    result.Append(rule);
                continue;
            }

            if (Targets(rule[..brace]).Any())
                continue;
            var declarations = rule[(brace + 1)..].Split(';')
                .Where(d => Targets(d).All(t => t.StartsWith('#') && _gradients.Contains(t[1..]) && !_tiles.Contains(t[1..])));
            result.Append(rule, 0, brace + 1).AppendJoin(';', declarations).Append('}');
        }

        return result.ToString();
    }

    private bool IsSmallEnough()
    {
        if (Measure("", 0) is not { } drawing)
            return false;
        var (elements, depth) = drawing;
        foreach (var (tile, isPerPoint) in _inherited)
        {
            if (Measure(tile, 0) is not { } size)
                return false;
            elements += Math.Min(MaxElements, drawing.Elements) * size.Elements * (isPerPoint ? _maxPoints : 1);
            depth = Math.Max(depth, drawing.Depth + size.Depth);
            if (elements > MaxElements)
                return false;
        }

        return elements <= MaxElements && depth <= MaxDepth;
    }

    /// <summary>Null if it is too large, leads back to itself, or repeats something that is repeated itself.</summary>
    private (long Elements, int Depth)? Measure(string id, int level)
    {
        if (!_parts.TryGetValue(id, out var part))
            return (0, 0);
        if (part.Size is { } known)
            return known;
        if (part.IsMeasuring || level > MaxDepth)
            return null;
        part.IsMeasuring = true;
        long elements = part.Elements;
        var depth = part.Depth;
        foreach (var (name, reference) in part.References)
        {
            if (Measure(name, level + 1) is not { } size)
                return null;
            var target = _parts.GetValueOrDefault(name);
            var repeats = target is not null && (target.IsTile || target.HasTiles);
            if (repeats && part.IsTile && !reference.IsBase)
                return null;
            part.HasTiles |= repeats;
            elements += size.Elements * reference.Times;
            depth = Math.Max(depth, reference.Depth + size.Depth);
            if (elements > MaxElements || depth > MaxDepth)
                return null;
        }

        part.IsMeasuring = false;
        part.Size = (elements, depth);
        return part.Size;
    }

    /// <summary>All references from one element to another.</summary>
    /// <param name="Depth">The deepest place of one, in levels from the element.</param>
    private readonly record struct Reference(int Depth, long Times, bool IsBase);

    /// <summary>An element with a name and everything in it.</summary>
    private sealed class Part
    {
        public long Elements;
        public int Depth;
        public bool IsTile, HasTiles, IsMeasuring;
        public (long Elements, int Depth)? Size;
        public Dictionary<string, Reference> References { get; } = new(StringComparer.Ordinal);
    }
}
