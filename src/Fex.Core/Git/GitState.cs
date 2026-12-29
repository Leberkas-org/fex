namespace Fex.Core.Git;

/// <param name="Branch">Null if a commit is checked out directly.</param>
/// <param name="Commit">Null if there are no commits yet.</param>
/// <param name="Upstream">The followed branch, such as "refs/remotes/origin/main". Null if there is none.</param>
/// <param name="IsUpstreamGone">The followed branch no longer exists.</param>
public sealed record GitHead(
    string? Branch, string? Commit, string? Upstream = null, string? UpstreamRemote = null, string? UpstreamBranch = null,
    bool IsUpstreamGone = false, int Ahead = 0, int Behind = 0)
{
    /// <summary>The branch, or the beginning of the commit's id.</summary>
    public string Name => Branch ?? ShortId(Commit ?? "");

    public static string ShortId(string id) => id.Length > 7 ? id[..7] : id;
}

public enum GitReferenceKind
{
    Branch,
    RemoteBranch,
    Tag,
}

/// <param name="FullName">Such as "refs/heads/main".</param>
/// <param name="Name">Without what all references of its kind start with.</param>
public sealed record GitReference(GitReferenceKind Kind, string FullName, string Name, string Commit);

/// <summary>Something that has begun and must be finished or given up before most other commands.</summary>
public enum GitOperation
{
    None,
    Merge,
    Rebase,
    CherryPick,
    Revert,

    /// <summary>Applying patches, which only a terminal offers.</summary>
    Patches,
}

public enum GitChangeKind
{
    Changed,
    New,
    Deleted,
    Renamed,
    Conflict,
}

/// <param name="Path">Relative to the root, with "/".</param>
/// <param name="OldPath">Only for renamed files.</param>
/// <param name="IsUntracked">Git does not know the file yet.</param>
public sealed record GitChange(string Path, GitChangeKind Kind, string? OldPath = null, bool IsUntracked = false);

public sealed record GitCommit(
    string Id, IReadOnlyList<string> Parents, string Author, string Email, DateTimeOffset Date, string Subject);

/// <param name="Message">The full message with its subject.</param>
/// <param name="Changes">Compared to the first parent.</param>
/// <param name="IsShortened">There are more changes than listed.</param>
public sealed record GitCommitDetails(GitCommit Commit, string Message, IReadOnlyList<GitChange> Changes, bool IsShortened);
