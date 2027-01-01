using System.Text.RegularExpressions;

namespace Fex.Core.Git;

/// <summary>What a commit means for the next version, by the rules of Conventional Commits.</summary>
public enum ChangeKind
{
    Breaking,
    Feature,
    Fix,

    /// <summary>Users do not notice it, such as "docs" or "test".</summary>
    Internal,

    /// <summary>The subject has no known prefix.</summary>
    Unknown,
}

/// <param name="Text">The subject without its prefix.</param>
public sealed partial record VersionChange(ChangeKind Kind, string Text)
{
    public static VersionChange Of(string subject, string body)
    {
        if (Subject.Match(subject) is not { Success: true } match)
            return new VersionChange(Footer.IsMatch(body) ? ChangeKind.Breaking : ChangeKind.Unknown, subject);
        var kind = match.Groups["breaking"].Success || Footer.IsMatch(body) ? ChangeKind.Breaking : match.Groups["type"].Value.ToLowerInvariant() switch
        {
            "feat" => ChangeKind.Feature,
            "fix" or "perf" or "revert" => ChangeKind.Fix,
            _ => ChangeKind.Internal,
        };
        return new VersionChange(kind, match.Groups["text"].Value);
    }

    [GeneratedRegex(
        @"^(?<type>feat|fix|perf|revert|docs|test|refactor|chore|ci|build|style)(?:\([^)]*\))?(?<breaking>!)?: +(?<text>\S.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Subject { get; }

    [GeneratedRegex(@"^BREAKING[ -]CHANGE: ", RegexOptions.Multiline)]
    private static partial Regex Footer { get; }
}

/// <param name="Latest">The version that comes before the next one. Null if there is none.</param>
/// <param name="Changes">Since then, the newest first. Null if <paramref name="Latest"/> is not in the history of the commit.</param>
/// <param name="Next">A suggestion that no tag has yet.</param>
public sealed record VersionHistory(TagVersion? Latest, IReadOnlyList<VersionChange>? Changes, TagVersion Next)
{
    /// <param name="tags">The names of all tags.</param>
    public static VersionHistory Of(TagVersion? latest, IReadOnlyList<VersionChange>? changes, IEnumerable<string> tags)
    {
        var next = latest is null ? TagVersion.First : After(latest, changes ?? []);
        var taken = tags.ToHashSet(StringComparer.OrdinalIgnoreCase);
        while (taken.Contains(next.TagName))
            next = next.Next;
        return new VersionHistory(latest, changes, next);
    }

    /// <summary>For when the commits are not known.</summary>
    public static VersionHistory OfTags(IReadOnlyCollection<string> tags) => Of(TagVersion.Latest(tags), null, tags);

    private static TagVersion After(TagVersion latest, IReadOnlyList<VersionChange> changes)
    {
        // Before version 1, a change that breaks something raises the second number.
        var needed = Level.Patch;
        if (changes.Any(c => c.Kind == ChangeKind.Breaking))
            needed = latest.Major.IsZero ? Level.Minor : Level.Major;
        else if (changes.Any(c => c.Kind == ChangeKind.Feature))
            needed = Level.Minor;

        // The version that a preview leads to already counts for as much as its own numbers say.
        if (latest.Suffix.Length > 0)
        {
            var own = !latest.Patch.IsZero ? Level.Patch : !latest.Minor.IsZero ? Level.Minor : Level.Major;
            if (needed <= own)
                return latest.Next;
        }

        return needed switch
        {
            Level.Major => new TagVersion(latest.Major + 1, 0, 0),
            Level.Minor => new TagVersion(latest.Major, latest.Minor + 1, 0),
            _ => latest.Next,
        };
    }

    private enum Level
    {
        Patch,
        Minor,
        Major,
    }
}
