namespace Fex.Core.Git;

/// <summary>What the user can do with a repository.</summary>
public abstract record GitCommand
{
    private GitCommand() { }

    public sealed record Fetch : GitCommand;

    public sealed record Pull : GitCommand;

    /// <param name="Remote">For a branch that is not on a server yet. Null if there is only one remote.</param>
    public sealed record Push(string? Remote = null) : GitCommand;

    /// <param name="Reference">The full name of a local or remote branch.</param>
    public sealed record Switch(string Reference) : GitCommand;

    public sealed record CreateBranch(string Name) : GitCommand;

    /// <summary>Creates a tag without a message, and also pushes it if a remote is given.</summary>
    /// <param name="Target">The id of the commit.</param>
    /// <param name="Remote">Null to keep the tag here.</param>
    public sealed record CreateTag(
        string Name, string Target, string? Remote = null, UnpushedCommit Unpushed = UnpushedCommit.Ask) : GitCommand;

    public sealed record Commit(IReadOnlyList<GitChange> Files, string Message) : GitCommand;

    /// <summary>Gives up an unfinished merge, rebase or similar operation.</summary>
    public sealed record Abort : GitCommand;

    /// <summary>Adds the remote "origin", or gives it another address.</summary>
    public sealed record SetOrigin(GitAddress Address) : GitCommand;

    /// <summary>What to show while it runs.</summary>
    public string Title => this switch
    {
        Fetch => "Fetching",
        Pull => "Pulling",
        Push => "Pushing",
        Switch => "Switching branch",
        CreateBranch => "Creating branch",
        CreateTag => "Creating tag",
        Commit => "Committing",
        Abort => "Aborting",
        _ => "Setting origin",
    };
}

/// <summary>What to do if a tag should be pushed, but its commit is on no branch of the server.</summary>
public enum UnpushedCommit
{
    /// <summary>Ends with <see cref="GitResult.AskAboutUnpushed"/>.</summary>
    Ask,
    Refuse,
    Push,
}

/// <summary>The user's answer to whether the hooks of a repository may run.</summary>
public enum HookAnswer
{
    /// <summary>Not asked yet.</summary>
    None,
    Skip,
    Run,
}

public abstract record GitResult
{
    private GitResult() { }

    public sealed record Done : GitResult;

    /// <param name="Message">What git said, or why the app did not even start it.</param>
    public sealed record Failed(string Message) : GitResult;

    /// <summary>Nothing has happened yet. The command would run these hooks, and the user has to decide.</summary>
    public sealed record AskAboutHooks(RepositoryHooks Hooks) : GitResult;

    /// <summary>Nothing has happened yet. The user has to choose where to push to.</summary>
    public sealed record AskForRemote(IReadOnlyList<string> Remotes) : GitResult;

    /// <summary>Nothing has happened yet. Pushing the tag would upload a commit without its branch.</summary>
    public sealed record AskAboutUnpushed : GitResult;

    /// <summary>Files have conflicts, which the user has to resolve.</summary>
    public sealed record Stopped : GitResult;

    public sealed record Cancelled : GitResult;

    /// <summary>Another command is running.</summary>
    public sealed record Busy : GitResult;
}
