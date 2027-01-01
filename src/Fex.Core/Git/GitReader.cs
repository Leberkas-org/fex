using System.Globalization;

namespace Fex.Core.Git;

/// <summary>Reads the state of a repository with output formats of git that are meant for programs.</summary>
internal static class GitReader
{
    private const string CommitFormat = "--format=%H%x00%P%x00%aN%x00%aE%x00%at%x00%s";
    private const int MaxChanges = 1000;

    /// <summary>Lets git check the repository.</summary>
    /// <returns>Null if git sees something else there than the app.</returns>
    /// <exception cref="GitException">Git refuses the repository. The message says why.</exception>
    public static async Task<bool> IsRepository(GitContext git, CancellationToken cancellation)
    {
        var output = await Ask(git, ["rev-parse", "--show-toplevel"], cancellation);
        return string.Equals(
            GitProgram.RealPath(output.TrimEnd('\n').Replace('/', '\\')), GitProgram.RealPath(git.Root),
            StringComparison.OrdinalIgnoreCase);
    }

    public static async Task<GitHead> ReadHead(GitContext git, CancellationToken cancellation)
    {
        const string start = "refs/heads/";
        var branch = await git.Read(["symbolic-ref", "-q", "HEAD"], cancellation);
        var commit = await git.Read(["rev-parse", "--verify", "-q", "HEAD^{commit}"], cancellation);
        var id = commit.IsOk ? commit.Text.Trim() : null;
        var reference = branch.IsOk ? branch.Text.Trim() : null;
        if (reference?.StartsWith(start, StringComparison.Ordinal) != true)
        {
            // Without a branch and without a commit, the repository is damaged.
            return id is null ? throw new GitException(GitMessages.Clean(branch.Error + commit.Error)) : new GitHead(null, id);
        }

        var name = reference[start.Length..];
        if (id is null)
            return new GitHead(name, null);

        var fields = (await Ask(git,
        [
            "for-each-ref",
            "--format=%(upstream)%00%(upstream:remotename)%00%(upstream:remoteref)%00%(upstream:track,nobracket)",
            reference,
        ], cancellation)).TrimEnd('\n').Split('\0');
        if (fields is not [{ Length: > 0 } upstream, var remote, var remoteBranch, var track])
            return new GitHead(name, id);
        return new GitHead(name, id, upstream, remote, remoteBranch, track == "gone", Count(track, "ahead "), Count(track, "behind "));
    }

    private static int Count(string track, string word)
    {
        var at = track.IndexOf(word, StringComparison.Ordinal);
        var digits = at < 0 ? "" : string.Concat(track[(at + word.Length)..].TakeWhile(char.IsAsciiDigit));
        return digits.Length == 0 ? 0 : int.Parse(digits, CultureInfo.InvariantCulture);
    }

    /// <summary>Branches and tags. Those that do not lead to a commit are left out.</summary>
    public static async Task<IReadOnlyList<GitReference>> ReadReferences(GitContext git, CancellationToken cancellation)
    {
        var output = await Ask(git,
        [
            "for-each-ref", "--format=%(refname)%00%(objecttype)%00%(objectname)%00%(*objecttype)%00%(*objectname)%00%(symref)",
            "refs/heads", "refs/remotes", "refs/tags",
        ], cancellation);
        var references = new List<GitReference>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Split('\0') is not [var name, var type, var id, var targetType, var target, var link] || link.Length > 0)
                continue;
            var commit = type == "commit" ? id : targetType == "commit" ? target : null;
            if (commit is not null)
                references.Add(ToReference(name, commit));
        }

        return references;
    }

    private static GitReference ToReference(string name, string commit)
    {
        var (kind, start) = name switch
        {
            _ when name.StartsWith("refs/heads/", StringComparison.Ordinal) => (GitReferenceKind.Branch, "refs/heads/"),
            _ when name.StartsWith("refs/remotes/", StringComparison.Ordinal) => (GitReferenceKind.RemoteBranch, "refs/remotes/"),
            _ => (GitReferenceKind.Tag, "refs/tags/"),
        };
        return new GitReference(kind, name, name[start.Length..], commit);
    }

    /// <summary>Commits that can be reached from the tips, children before their parents.</summary>
    public static async Task<IReadOnlyList<GitCommit>> ReadCommits(
        GitContext git, IReadOnlyCollection<string> tips, int skip, int count, CancellationToken cancellation)
    {
        if (tips.Count == 0)
            return [];
        var output = await Ask(git,
        [
            "log", "-z", "--no-patch", "--no-show-signature", "--no-ext-diff", "--no-textconv", "--no-notes",
            "--encoding=UTF-8", $"--skip={skip}", $"--max-count={count}", CommitFormat, "--stdin",
        ], cancellation, string.Join('\n', tips) + "\n");
        var fields = output.Split('\0');
        var commits = new List<GitCommit>(fields.Length / 6);
        for (var i = 0; i + 5 < fields.Length; i += 6)
            commits.Add(ToCommit(fields.AsSpan(i, 6)));
        return ChildrenFirst(commits);
    }

    /// <summary>
    /// Git lists commits by date, because it would have to read the whole history for a perfect order. Commits of the same
    /// second or with wrong dates can then come before their children, which this repairs among the commits of one page.
    /// </summary>
    internal static IReadOnlyList<GitCommit> ChildrenFirst(IReadOnlyList<GitCommit> commits)
    {
        var indexes = commits.Select((c, i) => (c.Id, i)).ToDictionary(p => p.Id, p => p.i);
        var waitsFor = new int[commits.Count];
        foreach (var parent in commits.SelectMany(c => c.Parents.Distinct()))
        {
            if (indexes.TryGetValue(parent, out var index))
                waitsFor[index]++;
        }

        var ready = new PriorityQueue<int, int>();
        for (var i = 0; i < commits.Count; i++)
        {
            if (waitsFor[i] == 0)
                ready.Enqueue(i, i);
        }

        var ordered = new List<GitCommit>(commits.Count);
        while (ready.TryDequeue(out var next, out _))
        {
            ordered.Add(commits[next]);
            foreach (var parent in commits[next].Parents.Distinct())
            {
                if (indexes.TryGetValue(parent, out var index) && --waitsFor[index] == 0)
                    ready.Enqueue(index, index);
            }
        }

        return ordered;
    }

    private static GitCommit ToCommit(ReadOnlySpan<string> fields) => new(
        fields[0], fields[1].Split(' ', StringSplitOptions.RemoveEmptyEntries), fields[2], fields[3],
        ToDate(fields[4]), fields[5]);

    /// <summary>Anything can be stored as the date of a commit.</summary>
    private static DateTimeOffset ToDate(string seconds)
    {
        _ = long.TryParse(seconds, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value);
        return DateTimeOffset.FromUnixTimeSeconds(
            Math.Clamp(value, DateTimeOffset.MinValue.ToUnixTimeSeconds(), DateTimeOffset.MaxValue.ToUnixTimeSeconds()));
    }

    /// <summary>What has changed since the latest version in the history of a commit, and which version could be next.</summary>
    public static async Task<VersionHistory> ReadVersionHistory(GitContext git, string commit, CancellationToken cancellation)
    {
        var all = await Tags();
        if (TagVersion.Latest(await Tags($"--merged={commit}")) is not { } latest)
            return VersionHistory.OfTags(all);

        // The limit only matters if nobody has made a version for ages, and then the newest commits say enough.
        var fields = (await Ask(git,
        [
            "log", "-z", "--no-merges", "--no-patch", "--no-show-signature", "--no-notes", "--encoding=UTF-8", "--max-count=10000",
            "--format=%s%x00%b", "--end-of-options", $"refs/tags/{latest.TagName}..{commit}", "--",
        ], cancellation)).Split('\0');
        var changes = new List<VersionChange>(fields.Length / 2);
        for (var i = 0; i + 1 < fields.Length; i += 2)
            changes.Add(VersionChange.Of(fields[i], fields[i + 1]));
        return VersionHistory.Of(latest, changes, all);

        async Task<string[]> Tags(params string[] filter) =>
            (await Ask(git, ["for-each-ref", "--format=%(refname:strip=2)", .. filter, "refs/tags"], cancellation))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <param name="id">The full id of a commit.</param>
    public static async Task<GitCommitDetails> ReadDetails(GitContext git, string id, CancellationToken cancellation)
    {
        var text = await Ask(git,
        [
            "show", "--no-patch", "--no-show-signature", "--no-ext-diff", "--no-textconv", "--no-notes", "--encoding=UTF-8",
            CommitFormat + "%x00%B", "--end-of-options", id,
        ], cancellation);
        var fields = text.Split('\0');
        var commit = ToCommit(fields);
        IReadOnlyList<string> compared = commit.Parents is [var parent, ..] ? [parent, id] : ["--root", id];

        // Similar files can be found only if their content is there, which is not so in a partial clone.
        var output = await git.Read(Compare("--find-renames"), cancellation);
        if (!output.IsOk)
            output = await git.Read(Compare("--find-renames=100%"), cancellation);
        if (!output.IsOk)
            throw new GitException(GitMessages.Clean(output.Error));
        var changes = ParseNames(output.Text);
        return new GitCommitDetails(commit, fields[6].Trim(), [.. changes.Take(MaxChanges)], changes.Count > MaxChanges);

        IEnumerable<string> Compare(string renames) =>
        [
            "diff-tree", "-r", "-z", "--no-commit-id", "--name-status", "--no-ext-diff", "--no-textconv",
            "--ignore-submodules=dirty", renames, .. compared,
        ];
    }

    private static List<GitChange> ParseNames(string output)
    {
        var fields = output.Split('\0');
        var changes = new List<GitChange>();
        for (var i = 0; i + 1 < fields.Length;)
        {
            var status = fields[i++];
            if (status.StartsWith('R') || status.StartsWith('C'))
            {
                var (old, path) = (fields[i++], fields[i++]);
                changes.Add(status[0] == 'R' ? new(path, GitChangeKind.Renamed, old) : new(path, GitChangeKind.New));
                continue;
            }

            changes.Add(new GitChange(fields[i++], status switch
            {
                "A" => GitChangeKind.New,
                "D" => GitChangeKind.Deleted,
                _ => GitChangeKind.Changed,
            }));
        }

        return changes;
    }

    /// <summary>Everything that differs from the last commit, whether it is staged or not.</summary>
    public static async Task<IReadOnlyList<GitChange>> ReadChanges(GitContext git, CancellationToken cancellation)
    {
        string[] arguments = ["status", "--porcelain=v2", "-z", "--untracked-files=all", "--ignore-submodules=dirty", "--find-renames"];
        string output;
        try
        {
            output = await Ask(git, arguments, cancellation);
        }
        catch (GitException)
        {
            // While another program commits, Windows hides the file of the branch for a moment, and git believes there are no commits.
            await Task.Delay(100, cancellation);
            output = await Ask(git, arguments, cancellation);
        }

        var fields = output.Split('\0');
        var changes = new SortedDictionary<string, GitChange>(StringComparer.Ordinal);
        for (var i = 0; i < fields.Length; i++)
        {
            var field = fields[i];
            if (field.Length < 3)
                continue;
            switch (field[0])
            {
                case '1' when field.Split(' ', 9) is [_, var state, .., var path]:
                    Add(new GitChange(path, KindOf(state)));
                    break;
                case '2' when field.Split(' ', 10) is [_, var state, .., var path]:
                    // A file that was renamed and then deleted is only gone.
                    var old = fields[++i];
                    Add(state[1] == 'D'
                        ? new GitChange(old, GitChangeKind.Deleted)
                        : state[0] == 'R' || state[1] == 'R' ? new GitChange(path, GitChangeKind.Renamed, old) : new GitChange(path, GitChangeKind.New));
                    break;
                case 'u' when field.Split(' ', 11) is [.., var path]:
                    Add(new GitChange(path, GitChangeKind.Conflict));
                    break;

                // Another repository inside of this one ends with a slash. It cannot be committed as files.
                case '?' when !field.EndsWith('/'):
                    Add(new GitChange(field[2..], GitChangeKind.New, IsUntracked: true));
                    break;
            }
        }

        return [.. changes.Values];

        // A file that git should forget, but that is still there, is listed twice.
        void Add(GitChange change) => changes[change.Path] =
            changes.ContainsKey(change.Path) ? change with { Kind = GitChangeKind.Changed } : change;
    }

    private static GitChangeKind KindOf(string state) => state switch
    {
        [_, 'D'] or ['D', '.'] => GitChangeKind.Deleted,
        ['A', _] or [_, 'A'] => GitChangeKind.New,
        _ => GitChangeKind.Changed,
    };

    /// <summary>The files among these that use one of the filters.</summary>
    public static async Task<IReadOnlyList<string>> FindFiltered(
        GitContext git, IEnumerable<string> files, IReadOnlyCollection<string> filters, CancellationToken cancellation)
    {
        var fields = (await Ask(git, ["check-attr", "-z", "--stdin", "filter"], cancellation, string.Concat(files.Select(f => f + "\0"))))
            .Split('\0');
        return [.. Enumerable.Range(0, fields.Length / 3).Where(i => filters.Contains(fields[i * 3 + 2])).Select(i => fields[i * 3])];
    }

    public static async Task<string> Ask(
        GitContext git, IEnumerable<string> arguments, CancellationToken cancellation, string input = "")
    {
        var output = await git.Read(arguments, cancellation, input);
        return output.IsOk ? output.Text : throw new GitException(GitMessages.Clean(output.Error));
    }
}
