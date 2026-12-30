using System.Xml;
using System.Xml.Linq;
using Fex.Previews;

namespace Fex.Core.Solutions;

/// <summary>A file is damaged, or asks for too much work. The message is for the user.</summary>
internal sealed class SolutionFileException(string message) : Exception(message);

/// <summary>Reads each file once for a solution, and remembers what the result depends on.</summary>
internal sealed class SolutionFiles(CancellationToken cancellation)
{
    private const long MaxSize = 4 * 1024 * 1024;

    private readonly Dictionary<string, (XElement? Root, string? Problem)> _documents = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _existing = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>All files that were read or looked for.</summary>
    public HashSet<string> Used { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Projects whose path was checked. Others are never touched, because even looking for a file on another computer would send
    /// it the user's sign-in data.
    /// </summary>
    public HashSet<string> Allowed { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="full">Null if nothing may be read from there.</param>
    /// <param name="path">What the file says.</param>
    public string Allow(string? full, string path)
    {
        if (full is null)
            return path;
        Allowed.Add(full);
        return full;
    }

    public bool Exists(string path)
    {
        cancellation.ThrowIfCancellationRequested();
        Used.Add(path);
        if (!_existing.TryGetValue(path, out var exists))
            _existing[path] = exists = File.Exists(path);
        return exists;
    }

    /// <summary>The nearest file of that name in the folder or one above it. Links are not followed.</summary>
    public string? FindAbove(string folder, string name)
    {
        for (var current = folder; current is not null; current = Path.GetDirectoryName(current))
        {
            var path = Path.Combine(current, name);
            if (Exists(path))
                return RelativeReference.ResolvePath(path, name);
        }

        return null;
    }

    public string ReadText(string path)
    {
        using var reader = new StreamReader(Open(path));
        return reader.ReadToEnd();
    }

    /// <exception cref="SolutionFileException">The file cannot be read.</exception>
    public XElement ReadXml(string path)
    {
        cancellation.ThrowIfCancellationRequested();
        Used.Add(path);
        if (!_documents.TryGetValue(path, out var document))
            _documents[path] = document = Load(path);
        return document.Root ?? throw new SolutionFileException(document.Problem!);
    }

    private static (XElement? Root, string? Problem) Load(string path)
    {
        try
        {
            // A document type could name other files and grow without end.
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var stream = Open(path);
            using var reader = XmlReader.Create(stream, settings);
            return (XDocument.Load(reader).Root!, null);
        }
        catch (Exception e) when (e is XmlException or IOException or UnauthorizedAccessException or SolutionFileException)
        {
            return (null, $"{Path.GetFileName(path)}: {e.Message}");
        }
    }

    private static FileStream Open(string path)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length <= MaxSize)
            return stream;
        stream.Dispose();
        throw new SolutionFileException("The file is too large.");
    }
}
