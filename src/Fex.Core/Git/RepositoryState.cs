namespace Fex.Core.Git;

/// <summary>What is known about a repository at one moment.</summary>
public sealed record RepositoryState(string Root)
{
    /// <summary>Null until it has been read, or if git refuses the repository.</summary>
    public GitHead? Head { get; init; }

    /// <summary>Why git does not open the repository, in its own words.</summary>
    public string? Refusal { get; init; }

    public GitOperation Operation { get; init; }

    public IReadOnlyList<GitReference> References { get; init; } = [];

    public IReadOnlyList<string> Remotes { get; init; } = [];

    /// <summary>The address of the remote "origin", without a password.</summary>
    public string? Origin { get; init; }

    /// <summary>Null until someone has asked for it with <see cref="RepositoryParts.History"/>.</summary>
    public GitHistory? History { get; init; }

    /// <summary>Null until someone has asked for it with <see cref="RepositoryParts.Changes"/>.</summary>
    public IReadOnlyList<GitChange>? Changes { get; init; }

    /// <summary>Why the history or the changes could not be read.</summary>
    public string? Problem { get; init; }

    public RunningCommand? Running { get; init; }
}

/// <param name="Rows">How to draw the commits, one for each.</param>
/// <param name="HasMore">There are older commits.</param>
public sealed record GitHistory(IReadOnlyList<GitCommit> Commits, IReadOnlyList<GraphRow> Rows, bool HasMore)
{
    public static GitHistory Empty { get; } = new([], [], false);
}

/// <param name="Progress">Git's latest words. Empty at first.</param>
/// <param name="CanCancel">It has not changed anything yet, and waits for a server.</param>
public sealed record RunningCommand(string Title, string Progress, bool CanCancel);

/// <summary>What is visible, and therefore worth reading. The branch is always read.</summary>
[Flags]
public enum RepositoryParts
{
    None,
    History = 1,
    Changes = 2,
}
