using Fex.Core.Git;

namespace Fex.Core.Tests.Git;

public sealed class VersionHistoryTests : IDisposable
{
    private readonly GitSandbox _box = new();

    public void Dispose() => _box.Dispose();

    [Theory]
    [InlineData("feat: a", "", ChangeKind.Feature, "a")]
    [InlineData("Feat(ui): a: b", "", ChangeKind.Feature, "a: b")]
    [InlineData("fix: a", "", ChangeKind.Fix, "a")]
    [InlineData("perf: a", "", ChangeKind.Fix, "a")]
    [InlineData("docs: a", "", ChangeKind.Internal, "a")]
    [InlineData("feat!: a", "", ChangeKind.Breaking, "a")]
    [InlineData("refactor(x)!: a", "", ChangeKind.Breaking, "a")]
    [InlineData("fix: a", "text\n\nBREAKING CHANGE: b", ChangeKind.Breaking, "a")]
    [InlineData("fix: a", "BREAKING-CHANGE: b", ChangeKind.Breaking, "a")]
    [InlineData("fix: a", "this is no BREAKING CHANGE: b", ChangeKind.Fix, "a")]
    [InlineData("feature: a", "", ChangeKind.Unknown, "feature: a")]
    [InlineData("feat:a", "", ChangeKind.Unknown, "feat:a")]
    [InlineData("Update the thing", "", ChangeKind.Unknown, "Update the thing")]
    [InlineData("", "", ChangeKind.Unknown, "")]
    public void Commits_are_understood(string subject, string body, ChangeKind kind, string text) =>
        Assert.Equal(new VersionChange(kind, text), VersionChange.Of(subject, body));

    [Theory]
    [InlineData("v0.1.0", "fix! feat", "0.2.0")]
    [InlineData("v0.1.0", "fix feat docs", "0.2.0")]
    [InlineData("v0.1.0", "fix docs", "0.1.1")]
    [InlineData("v0.1.0", "docs", "0.1.1")]
    [InlineData("v0.1.0", "other", "0.1.1")]
    [InlineData("v0.1.0", "", "0.1.1")]
    [InlineData("v1.2.3", "fix feat!", "2.0.0")]
    [InlineData("v1.2.3", "fix feat", "1.3.0")]
    [InlineData("v1.2.3", "fix", "1.2.4")]
    [InlineData("v0.2.0-beta.1", "feat!", "0.2.0")]
    [InlineData("v1.3.0-beta.1", "feat", "1.3.0")]
    [InlineData("v1.3.0-beta.1", "feat!", "2.0.0")]
    [InlineData("v1.2.4-beta.1", "fix", "1.2.4")]
    [InlineData("v1.2.4-beta.1", "feat", "1.3.0")]
    [InlineData("v2.0.0-beta.1", "feat!", "2.0.0")]
    public void Changes_decide_about_the_next_version(string latest, string types, string next)
    {
        var changes = types.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => VersionChange.Of($"{t}: x", "")).ToList();
        Assert.Equal(next, VersionHistory.Of(TagVersion.Parse(latest), changes, [latest]).Next.ToString());
    }

    [Fact]
    public void Suggestion_is_never_taken()
    {
        Assert.Equal("1.0.3", VersionHistory.Of(TagVersion.Parse("1.0.0"), [], ["v1.0.0", "v1.0.1", "V1.0.2"]).Next.ToString());
        Assert.Equal("0.1.0", VersionHistory.OfTags(["other"]).Next.ToString());
    }

    [Fact]
    public async Task Commits_since_the_latest_version_of_the_branch_are_read()
    {
        async Task<VersionHistory> Read() =>
            await GitReader.ReadVersionHistory(await _box.Open(), _box.Git(_box.Repo, "rev-parse", "main"), CancellationToken.None);

        _box.Init().Commit("a", "feat: before the first version");
        var none = await Read();
        Assert.Null(none.Latest);
        Assert.Equal("0.1.0", none.Next.ToString());

        _box.Git(_box.Repo, "tag", "-a", "-m", "x", "v1.0.0");
        Assert.Empty((await Read()).Changes!);
        _box.Commit("a", "fix: one");
        _box.Git(_box.Repo, "tag", "not-a-version");
        _box.Git(_box.Repo, "tag", "file", "HEAD:a");
        _box.Git(_box.Repo, "switch", "-q", "-c", "other");
        _box.Commit("b", "feat: two \u732b\n\nwith a body\n\nBREAKING CHANGE: everything");
        _box.Git(_box.Repo, "switch", "-q", "main");
        _box.Git(_box.Repo, "merge", "-q", "--no-ff", "-m", "Merge other", "other");

        // A version on a branch of its own does not count, but its number is taken.
        _box.Git(_box.Repo, "switch", "-q", "-c", "elsewhere", "v1.0.0");
        _box.Commit("c");
        _box.Git(_box.Repo, "tag", "v2.0.0");

        var history = await Read();

        Assert.Equal("v1.0.0", history.Latest!.TagName);
        Assert.Equal(
            [new VersionChange(ChangeKind.Breaking, "two \u732b"), new VersionChange(ChangeKind.Fix, "one")], history.Changes!.OrderBy(c => c.Kind));
        Assert.Equal("2.0.1", history.Next.ToString());
    }

    [Fact]
    public async Task Version_on_another_branch_is_better_than_none()
    {
        _box.Init().Commit("a");
        _box.Git(_box.Repo, "switch", "-q", "-c", "other");
        _box.Commit("a");
        _box.Git(_box.Repo, "tag", "v0.3.0");

        var history = await GitReader.ReadVersionHistory(await _box.Open(), _box.Git(_box.Repo, "rev-parse", "main"), CancellationToken.None);

        Assert.Null(history.Changes);
        Assert.Equal(("v0.3.0", "0.3.1"), (history.Latest!.TagName, history.Next.ToString()));
    }
}
