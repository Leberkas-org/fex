using Fex.Core.Git;

namespace Fex.Core.Solutions;

public static class SolutionFinder
{
    /// <summary>
    /// The solutions in a folder and those above it, up to the root of its repository. Blocks while the disk is read.
    /// </summary>
    /// <returns>Full paths, the nearest ones first and then by name.</returns>
    public static IReadOnlyList<string> Find(string folder, CancellationToken cancellation = default)
    {
        var root = GitFolders.Find(folder)?.Root;
        var found = new List<string>();
        for (var current = folder; current is not null; current = Path.GetDirectoryName(current))
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                found.AddRange(Directory.EnumerateFiles(current, "*.slnx")
                    .Where(f => f.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.CurrentCultureIgnoreCase));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Those that can be read are enough.
            }

            if (root is not null && current.Equals(root, StringComparison.OrdinalIgnoreCase))
                break;
        }

        return found;
    }
}
