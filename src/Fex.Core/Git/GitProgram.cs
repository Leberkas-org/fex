using System.Diagnostics;

namespace Fex.Core.Git;

/// <summary>An installed git and the PATH that it and the programs it starts may use.</summary>
internal sealed record GitProgram(string File, string SearchPath)
{
    /// <summary>Settings can be overridden safely only since this version, see <see cref="GitSettings"/>.</summary>
    public static readonly Version Oldest = new(2, 31);

    /// <summary>
    /// Looks through PATH, but never into the opened repository. A program there could have come with the repository.
    /// </summary>
    /// <returns>Null if git is not installed.</returns>
    public static GitProgram? Find(string? searchPath, string root)
    {
        var realRoot = RealPath(root);
        var entries = (searchPath ?? "").Split(';')
            .Select(e => e.Trim().Trim('"'))
            .Where(e => Path.IsPathFullyQualified(e) && !IsInside(e, root, realRoot))
            .ToList();
        foreach (var entry in entries)
        {
            var file = Path.Combine(entry, "git.exe");
            if (System.IO.File.Exists(file) && !IsInside(file, root, realRoot))
                return new GitProgram(Path.GetFullPath(file), string.Join(';', entries));
        }

        return null;
    }

    /// <summary>Asks a program that has been found for its version. Null if it does not answer like git.</summary>
    public static Version? ParseVersion(string output)
    {
        const string start = "git version ";
        if (!output.StartsWith(start, StringComparison.Ordinal))
            return null;
        var numbers = output[start.Length..].Trim().Split('.', ' ', '-').TakeWhile(p => int.TryParse(p, out _)).Take(3);
        return Version.TryParse(string.Join('.', numbers), out var version) ? version : null;
    }

    private static bool IsInside(string path, string root, string realRoot) =>
        Paths.IsSameOrInside(path, root) || Paths.IsSameOrInside(RealPath(path), realRoot);

    /// <summary>Follows the links in every part of the path.</summary>
    internal static string RealPath(string path)
    {
        try
        {
            // The limit ends links that lead to each other.
            path = Path.GetFullPath(path);
            for (var i = 0; i < 40; i++)
            {
                if (FollowFirstLink(path) is not { } followed)
                    return path;
                path = followed;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Debug.WriteLine(e.Message);
        }

        return path;
    }

    private static string? FollowFirstLink(string path)
    {
        var current = Path.GetPathRoot(path)!;
        foreach (var part in path[current.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            var parent = current;
            current = Path.Combine(current, part);
            if (new DirectoryInfo(current).LinkTarget is { } target)
                return Path.GetFullPath(Path.Combine(parent, target) + path[current.Length..]);
        }

        return null;
    }
}

internal static class Paths
{
    public static bool IsSameOrInside(string path, string folder)
    {
        path = path.Replace('/', '\\').TrimEnd('\\');
        folder = folder.Replace('/', '\\').TrimEnd('\\');
        return path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
            && (path.Length == folder.Length || path[folder.Length] == '\\');
    }
}
