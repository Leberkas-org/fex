using Fex.Core.Git;

namespace Fex.Core.Claude;

/// <summary>The sessions in the order of the list.</summary>
/// <param name="Here">Those that belong to the open folder.</param>
public sealed record SessionGroups(
    IReadOnlyList<ClaudeSession> NeedUser, IReadOnlyList<ClaudeSession> Here, IReadOnlyList<ClaudeSession> Elsewhere, IReadOnlyList<ClaudeSession> NotRunning)
{
    /// <param name="folder">The path of the open folder. Null for This PC and Quick access.</param>
    /// <param name="root">The root of the repository around it, if there is one.</param>
    public static SessionGroups Of(IReadOnlyList<ClaudeSession> sessions, string? folder, string? root)
    {
        var running = sessions.Where(s => s.IsRunning && s.State != ClaudeState.NeedsUser).OrderBy(s => s.State).ToLookup(s => BelongsTo(s, folder, root));
        return new(
            [.. sessions.Where(s => s.State == ClaudeState.NeedsUser).OrderBy(s => !BelongsTo(s, folder, root))], [.. running[true]], [.. running[false]],
            [.. sessions.Where(s => !s.IsRunning)]);
    }

    /// <summary>Anywhere in the repository of the folder. Outside of repositories only in the folder itself.</summary>
    public static bool BelongsTo(ClaudeSession session, string? folder, string? root) =>
        folder is not null
        && (root is not null ? Paths.IsSameOrInside(session.Folder, root) : Paths.IsSameOrInside(session.Folder, folder) && Paths.IsSameOrInside(folder, session.Folder));

    /// <summary>Of the running sessions that belong to the folder. Null if there is none.</summary>
    public static ClaudeState? MostUrgent(IReadOnlyList<ClaudeSession> sessions, string? folder, string? root)
    {
        var states = sessions.Where(s => s.IsRunning && BelongsTo(s, folder, root)).Select(s => s.State).ToList();
        return states.Count == 0 ? null : states.Min();
    }
}
