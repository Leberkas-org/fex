namespace Fex.Core.Git;

/// <param name="Root">The working folder.</param>
/// <param name="GitFolder">What belongs to this working folder only, such as HEAD.</param>
/// <param name="CommonFolder">What all worktrees of the repository share, such as branches.</param>
public sealed record GitFolders(string Root, string GitFolder, string CommonFolder)
{
    /// <summary>Looks for the repository a folder lies in, from the folder upwards. Blocks while the disk is read.</summary>
    /// <returns>Null outside of repositories.</returns>
    public static GitFolders? Find(string folder)
    {
        for (var current = folder; current is not null; current = Path.GetDirectoryName(current))
        {
            var git = Path.Combine(current, ".git");
            try
            {
                if (Directory.Exists(git) && IsGitFolder(git))
                    return new GitFolders(current, git, git);

                // Git does not look further up either if this file leads nowhere.
                if (File.Exists(git))
                    return FromFile(current, git);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>Worktrees and submodules have a file that names the actual folder.</summary>
    private static GitFolders? FromFile(string root, string file)
    {
        const string start = "gitdir:";
        if (new FileInfo(file).Length > 64 * 1024 || File.ReadAllText(file) is not { } text
            || !text.StartsWith(start, StringComparison.Ordinal))
            return null;
        var folder = Path.GetFullPath(text[start.Length..].Trim(), root);
        if (!File.Exists(Path.Combine(folder, "HEAD")))
            return null;
        var link = Path.Combine(folder, "commondir");
        var common = File.Exists(link) ? Path.GetFullPath(File.ReadAllText(link).Trim(), folder) : folder;
        return IsGitFolder(common) ? new GitFolders(root, folder, common) : null;
    }

    private static bool IsGitFolder(string folder) =>
        File.Exists(Path.Combine(folder, "HEAD")) && Directory.Exists(Path.Combine(folder, "objects"));

    /// <summary>Blocks while the disk is read.</summary>
    public GitOperation FindOperation()
    {
        bool HasFile(string name) => File.Exists(Path.Combine(GitFolder, name));
        bool HasFolder(string name) => Directory.Exists(Path.Combine(GitFolder, name));
        if (HasFolder("rebase-merge"))
            return GitOperation.Rebase;
        if (HasFolder("rebase-apply"))
            return HasFile(@"rebase-apply\applying") ? GitOperation.Patches : GitOperation.Rebase;
        if (HasFile("MERGE_HEAD"))
            return GitOperation.Merge;
        if (HasFile("CHERRY_PICK_HEAD"))
            return GitOperation.CherryPick;
        return HasFile("REVERT_HEAD") ? GitOperation.Revert : GitOperation.None;
    }
}
