namespace Fex.Core.Git;

/// <param name="Folder">Where the user can look at them. Null if they are only named in the settings.</param>
public sealed record RepositoryHooks(IReadOnlyList<string> Names, string? Folder);

/// <summary>Finds the hooks a command would run.</summary>
internal static class GitHooks
{
    private static readonly string[] Always = ["reference-transaction", "post-index-change"];

    /// <summary>
    /// All hooks a command can trigger, directly or through other commands that it consists of. "pre-auto-gc" is missing
    /// because fex turns off cleaning up.
    /// </summary>
    public static IReadOnlyList<string> TriggeredBy(GitCommand command) => command switch
    {
        GitCommand.Fetch => ["reference-transaction"],
        GitCommand.CreateTag { Remote: null } => ["reference-transaction"],
        GitCommand.Push or GitCommand.CreateTag => ["pre-push", "reference-transaction"],
        GitCommand.Commit => ["pre-commit", "prepare-commit-msg", "commit-msg", "post-commit", .. Always],
        GitCommand.Switch or GitCommand.CreateBranch => ["post-checkout", .. Always],
        GitCommand.Pull =>
        [
            "pre-merge-commit", "prepare-commit-msg", "commit-msg", "post-merge", "pre-rebase", "post-checkout", "pre-commit",
            "post-commit", "post-rewrite", "applypatch-msg", "pre-applypatch", "post-applypatch", .. Always,
        ],
        GitCommand.SetOrigin => [],
        GitCommand.Abort => ["post-checkout", "post-merge", "post-rewrite", .. Always],
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    /// <summary>Hooks in a repository on this computer that receives a push. Git runs them here.</summary>
    public static readonly IReadOnlyList<string> OfReceiver =
        ["pre-receive", "update", "post-receive", "post-update", "proc-receive", "push-to-checkout", .. Always];

    /// <summary>The user's own hooks folder for all repositories, which needs no approval.</summary>
    public static string? FolderOfUser(GitContext context) =>
        context.Settings.All.LastOrDefault(s => s is { IsFromRepository: false, Key: "core.hookspath" }) is { Value: { } value }
        && Expand(value, context) is { } folder && Path.IsPathFullyQualified(folder)
        && !Paths.IsSameOrInside(GitProgram.RealPath(folder), GitProgram.RealPath(context.Root))
            ? folder
            : null;

    /// <summary>The hooks of the repository that a command would run. Null if there are none.</summary>
    /// <param name="commonFolder">Holds what all worktrees share.</param>
    public static RepositoryHooks? Find(GitContext context, string commonFolder, IReadOnlyList<string> triggered)
    {
        var configured = context.Settings.ConfiguredHooks
            .Where(h => h.IsFromRepository).SelectMany(h => h.Events).Where(triggered.Contains);
        var folder = FolderOf(context, commonFolder);
        var files = folder is null ? [] : triggered.Where(h => Exists(folder, h)).ToList();
        IReadOnlyList<string> names = [.. files.Union(configured)];
        return names.Count == 0 ? null : new RepositoryHooks(names, files.Count > 0 ? folder : null);
    }

    /// <summary>Null if git would use the user's own folder.</summary>
    private static string? FolderOf(GitContext context, string commonFolder)
    {
        if (context.Settings.Last("core.hookspath") is not { Value: { } value } setting)
            return Path.Combine(commonFolder, "hooks");
        if (!setting.IsFromRepository && FolderOfUser(context) is not null)
            return null;
        return Path.GetFullPath(Expand(value, context) ?? value, context.Root);
    }

    public static bool Exists(string folder, string hook)
    {
        var path = Path.Combine(folder, hook);
        return File.Exists(path) || File.Exists(path + ".exe");
    }

    private static string? Expand(string path, GitContext context)
    {
        if (path != "~" && !path.StartsWith("~/", StringComparison.Ordinal) && !path.StartsWith("~\\", StringComparison.Ordinal))
            return path;
        var home = context.Runner.Variable("HOME") ?? context.Runner.Variable("USERPROFILE");
        return home is null ? null : Path.Combine(home, path[1..].TrimStart('/', '\\'));
    }
}
