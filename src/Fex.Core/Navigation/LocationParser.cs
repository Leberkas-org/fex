using System.Diagnostics.CodeAnalysis;

namespace Fex.Core.Navigation;

/// <summary>Turns typed or passed text into a <see cref="Location"/> without touching the disk.</summary>
public static class LocationParser
{
    public static bool TryParse(
        string? text,
        [NotNullWhen(true)] out Location? location,
        [NotNullWhen(false)] out string? error)
    {
        location = null;
        error = null;

        var input = Environment.ExpandEnvironmentVariables((text ?? "").Trim().Trim('"').Trim());
        if (input.Length == 0)
        {
            error = "Enter a folder path.";
            return false;
        }

        if (Is(input, Location.ThisPc))
            location = Location.ThisPc;
        else if (Is(input, Location.QuickAccess))
            location = Location.QuickAccess;
        else
            location = ParsePath(input, out error);

        return location is not null;
    }

    private static bool Is(string input, Location location) =>
        input.Equals(location.Address, StringComparison.OrdinalIgnoreCase);

    private static FolderLocation? ParsePath(string input, out string? error)
    {
        error = null;
        var path = input.Replace('/', '\\');

        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            path = @"\\" + path[8..];
        else if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
            path = path[4..];

        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            var parts = path[2..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || parts[0] is "." or "?")
            {
                error = $"'{input}' is not supported. Enter a server and a share, such as \\\\server\\share.";
                return null;
            }

            path = @"\\" + string.Join('\\', parts);
        }
        else if (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':')
        {
            if (path.Length == 2)
                path += '\\';
            else if (path[2] != '\\')
                return Invalid(input, out error);
        }
        else if (path.Contains(':'))
        {
            // shell:..., ::{GUID}, http:... and the like
            error = $"The location '{input}' is not supported.";
            return null;
        }
        else
        {
            return Invalid(input, out error);
        }

        if (path.AsSpan(2).ContainsAny("<>\"|?*:\0"))
            return Invalid(input, out error);

        return FromAbsolutePath(path);
    }

    private static FolderLocation? Invalid(string input, out string error)
    {
        error = $"'{input}' is not a valid folder path.";
        return null;
    }

    private static FolderLocation FromAbsolutePath(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full)!;
        if (full.Length > root.Length)
            full = full.TrimEnd('\\');
        if (full[1] == ':')
            full = char.ToUpperInvariant(full[0]) + full[1..];
        return new FolderLocation(full);
    }

    /// <summary>For paths the app got from Windows, which are known to be absolute.</summary>
    public static Location FromPath(string path) =>
        TryParse(path, out var location, out var error) ? location : throw new ArgumentException(error, nameof(path));
}
