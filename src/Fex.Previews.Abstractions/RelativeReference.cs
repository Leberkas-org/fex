namespace Fex.Previews;

/// <summary>
/// Finds what a document refers to with a relative path. Merely looking for a file on another computer would send it the user's
/// sign-in data, so nothing is touched before it is clear that the path stays where the document is.
/// </summary>
public static class RelativeReference
{
    private static readonly HashSet<string> Devices = new(
        ["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", .. Enumerable.Range(0, 10).SelectMany(i => new[] { $"COM{i}", $"LPT{i}" })],
        StringComparer.OrdinalIgnoreCase);

    /// <param name="document">Full path of the file with the reference.</param>
    /// <param name="reference">As it is in the file, such as "docs/a%20b.md#part".</param>
    /// <returns>
    /// The full path on the same drive or share. It need not exist. Null if the reference is not relative or leads elsewhere.
    /// </returns>
    public static string? Resolve(string document, string reference) => Check(document, reference, Locate);

    /// <summary>
    /// The same for files that name others by their plain path, in which "%20" and "#" have no special meaning. A folder can be
    /// named "C#".
    /// </summary>
    /// <param name="path">As it is in the file, such as "..\C#\a b.csproj".</param>
    public static string? ResolvePath(string document, string path) => Check(document, path, LocatePath);

    private static string? Check(string document, string reference, Func<string, string, string?> locate)
    {
        try
        {
            return locate(document, reference) is { } path && !HasLink(Path.GetDirectoryName(document)!, path) ? path : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The same without touching any file, and therefore without noticing links on the way.</summary>
    internal static string? Locate(string document, string reference)
    {
        var end = reference.AsSpan().IndexOfAny('#', '?');
        return LocatePath(document, Uri.UnescapeDataString(end < 0 ? reference : reference[..end]));
    }

    private static string? LocatePath(string document, string path)
    {
        path = path.Trim().Replace('/', '\\');
        if (path.Length == 0 || path.StartsWith('\\') || path.AsSpan().IndexOfAny(":*?\"<>|") >= 0 || path.Any(char.IsControl)
            || path.Split('\\').Any(IsDevice))
            return null;
        if (Path.GetDirectoryName(document) is not { } folder || Path.GetPathRoot(document) is not { Length: > 0 } root)
            return null;
        var full = Path.GetFullPath(Path.Combine(folder, path));
        return IsWithin(full, root) ? full : null;
    }

    private static bool IsDevice(string part)
    {
        var dot = part.IndexOf('.');
        return Devices.Contains((dot < 0 ? part : part[..dot]).TrimEnd(' '));
    }

    /// <summary>
    /// A link beside the document could lead anywhere. Goes from the top down, so that nothing behind a link is touched. The
    /// folders of the document itself are where the user already is.
    /// </summary>
    private static bool HasLink(string folder, string target)
    {
        var parts = new Stack<string>();
        for (var part = target; part is not null && !IsWithin(folder, part); part = Path.GetDirectoryName(part))
            parts.Push(part);
        foreach (var part in parts)
        {
            FileSystemInfo info = new FileInfo(part);
            if (info.Attributes == (FileAttributes)(-1))
                return false;
            if (info.LinkTarget is not null)
                return true;
        }

        return false;
    }

    private static bool IsWithin(string path, string folder) =>
        path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
        && (path.Length == folder.Length || folder.EndsWith('\\') || path[folder.Length] == '\\');
}
