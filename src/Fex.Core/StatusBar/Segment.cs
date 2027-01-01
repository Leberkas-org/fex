using System.Globalization;
using System.Text.RegularExpressions;
using Fex.Core.Claude;
using Fex.Core.Git;

namespace Fex.Core.StatusBar;

/// <summary>In the order in which they are shown. The first two are on the left.</summary>
public enum SegmentKind
{
    Items,
    Selection,
    Sessions,
    Conflicts,
    Operation,
    Changes,
    Progress,
    Sync,
    Branch,
    FreeSpace,
}

/// <param name="Name">The same in words, for screen readers and tooltips.</param>
/// <param name="Hint">What a click does. Null if it does nothing.</param>
/// <param name="Progress">From 0 to 1. Null if it is not known.</param>
/// <param name="IsBranch">False if a commit is checked out directly.</param>
/// <param name="Claude">The most urgent state in a segment of sessions.</param>
public sealed record Segment(SegmentKind Kind, string Text, string Name, string? Hint, double? Progress = null, bool IsBranch = true, ClaudeState? Claude = null);

/// <summary>The running sessions of Claude Code that belong to a folder.</summary>
public sealed record SessionCounts(int NeedUser, int Working, int Running);

/// <summary>Something that runs in the background.</summary>
/// <param name="Progress">Git's latest words. Empty at first.</param>
/// <param name="Cancel">Null if it cannot be canceled.</param>
public sealed record Activity(string Title, string Progress, Action? Cancel);

/// <summary>What the segments are made of.</summary>
/// <param name="SelectedSize">Null if folders are selected.</param>
/// <param name="Opening">The name of a folder that is being opened.</param>
/// <param name="Activities">Only those that have run noticeably long.</param>
/// <param name="FreeSpace">Null if it is not known, or if there is no single drive.</param>
/// <param name="Drive">Such as "C:".</param>
/// <param name="Sessions">Null if there are none.</param>
public sealed record StatusBarState(
    int Items, int Selected, string? SelectedSize, string? Opening, RepositoryState? Repository, IReadOnlyList<Activity> Activities,
    string? FreeSpace = null, string? DriveSize = null, string? Drive = null, SessionCounts? Sessions = null);

public static partial class Segments
{
    /// <summary>What to show, in order. Empty with Powerline off.</summary>
    public static IReadOnlyList<Segment> Of(StatusBarState state, StatusBarOptions options) =>
        options.IsPowerline ? [.. All(state, options)] : [];

    private static IEnumerable<Segment> All(StatusBarState state, StatusBarOptions options)
    {
        var items = Count(state.Items, "item");
        if (state.Opening is { } opening)
            items += $", opening {opening}...";
        yield return new(SegmentKind.Items, items, items, "Select all");

        if (options.ShowSelection && state.Selected > 0)
        {
            var size = state.SelectedSize is { } bytes ? $", {bytes}" : "";
            yield return new(SegmentKind.Selection, $"{Number(state.Selected)} selected{size}", $"{Count(state.Selected, "item")} selected{size}", "Clear the selection");
        }

        if (options.ShowSessions && state.Sessions is { Running: > 0 } sessions)
            yield return SessionsOf(sessions);

        var repository = state.Repository;
        var head = repository?.Refusal is null ? repository?.Head : null;
        if (head is not null)
        {
            var conflicts = repository!.Changes?.Count(c => c.Kind == GitChangeKind.Conflict) ?? 0;
            if (options.ShowChanges && conflicts > 0)
                yield return new(SegmentKind.Conflicts, Count(conflicts, "conflict"), Count(conflicts, "conflict"), "Show the changes");
            if (options.ShowOperation && OperationTexts(repository.Operation) is var (doing, name))
                yield return new(SegmentKind.Operation, doing, $"Unfinished {name}", "Show the changes");
            if (options.ShowChanges && repository.Changes is { Count: > 0 and var changes })
                yield return new(SegmentKind.Changes, Number(changes), Count(changes, "change"), "Show the changes");
        }

        if (options.ShowProgress && state.Activities.Count > 0)
            yield return ProgressOf(state.Activities);
        else if (options.ShowSync && head?.Branch is not null && repository!.Remotes.Count > 0)
            yield return SyncOf(head);

        if (repository is not null && options.BranchPlace != BranchPlace.CommandBar)
        {
            yield return head is null
                ? new(SegmentKind.Branch, "Git refused", "Git does not open this repository", "Show why")
                : new(SegmentKind.Branch, head.Name, head.Branch is null ? $"Commit {head.Name}, no branch" : $"Branch {head.Branch}", "Switch the branch", IsBranch: head.Branch is not null);
        }

        if (options.ShowFreeSpace && state.FreeSpace is { } free)
            yield return new(SegmentKind.FreeSpace, $"{free} free", $"{free} of {state.DriveSize} free on {state.Drive}", null);
    }

    private static Segment SessionsOf(SessionCounts sessions)
    {
        const string hint = "Show all Claude sessions";
        if (sessions.NeedUser > 0)
        {
            var verb = sessions.NeedUser == 1 ? "needs" : "need";
            return new(SegmentKind.Sessions, $"{Number(sessions.NeedUser)} {verb} you", $"{Count(sessions.NeedUser, "Claude session")} {verb} you", hint, Claude: ClaudeState.NeedsUser);
        }

        return sessions.Working > 0
            ? new(SegmentKind.Sessions, $"{Number(sessions.Working)} working", $"{Count(sessions.Working, "Claude session")} working", hint, Claude: ClaudeState.Working)
            : new(SegmentKind.Sessions, $"{Number(sessions.Running)} running", $"{Count(sessions.Running, "Claude session")} running", hint, Claude: ClaudeState.Ready);
    }

    private static Segment ProgressOf(IReadOnlyList<Activity> activities)
    {
        if (activities is not [var only])
            return new(SegmentKind.Progress, $"{activities.Count} running", $"{activities.Count} commands are running", "Show or cancel them");
        var percent = PercentOf(only.Progress);
        var text = percent is null ? $"{only.Title}..." : $"{only.Title} {percent}%";
        return new(SegmentKind.Progress, text, text, "Show or cancel it", percent / 100.0);
    }

    private static Segment SyncOf(GitHead head)
    {
        const string hint = "Fetch, pull or push";
        if (head.Upstream is null)
            return new(SegmentKind.Sync, "No upstream", "The branch has no upstream", hint);
        if (head.IsUpstreamGone)
            return new(SegmentKind.Sync, "Upstream gone", "The upstream of the branch no longer exists", hint);
        if (head is { Ahead: 0, Behind: 0 })
            return new(SegmentKind.Sync, "\u2713", "Up to date with the upstream", hint);
        string[] texts = [head.Ahead > 0 ? $"\u2191{Number(head.Ahead)}" : "", head.Behind > 0 ? $"\u2193{Number(head.Behind)}" : ""];
        string[] names = [head.Ahead > 0 ? $"{Count(head.Ahead, "commit")} ahead" : "", head.Behind > 0 ? $"{Count(head.Behind, "commit")} behind" : ""];
        return new(SegmentKind.Sync, string.Join(' ', texts.Where(t => t.Length > 0)), string.Join(", ", names.Where(t => t.Length > 0)), hint);
    }

    private static (string Doing, string Name)? OperationTexts(GitOperation operation) => operation switch
    {
        GitOperation.Merge => ("Merging", "merge"),
        GitOperation.Rebase => ("Rebasing", "rebase"),
        GitOperation.CherryPick => ("Cherry-picking", "cherry-pick"),
        GitOperation.Revert => ("Reverting", "revert"),
        GitOperation.Patches => ("Applying patches", "patches"),
        _ => null,
    };

    /// <summary>Git writes lines such as "Receiving objects:  55% (11/20)".</summary>
    internal static int? PercentOf(string progress) =>
        Percent().Match(progress) is { Success: true } match && int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture) is <= 100 and var percent
            ? percent
            : null;

    private static string Number(int count) => count.ToString("N0", CultureInfo.CurrentCulture);

    private static string Count(int count, string what) => count == 1 ? $"1 {what}" : $"{Number(count)} {what}s";

    [GeneratedRegex(@"(?<!\d)(\d{1,3})%")]
    private static partial Regex Percent();
}
