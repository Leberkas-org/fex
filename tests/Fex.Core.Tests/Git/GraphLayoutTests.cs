using Fex.Core.Git;

namespace Fex.Core.Tests.Git;

public sealed class GraphLayoutTests
{
    /// <summary>Commits as "id parent parent". The rows as "lane: from-to from-to".</summary>
    private static List<string> Layout(params string[] commits)
    {
        var layout = new GraphLayout();
        return [.. commits.Select(c => c.Split(' ')).Select(c => Describe(layout.Add(c[0], c[1..])))];
    }

    private static string Describe(GraphRow row) =>
        $"{row.Lane}:{string.Concat(row.Lines.Select(l => $" {l.From}-{l.To}"))}";

    [Fact]
    public void Straight_history() => Assert.Equal(["0:", "0: 0-0", "0: 0-0"], Layout("c b", "b a", "a"));

    [Fact]
    public void Merge_leads_to_both_parents() =>
        Assert.Equal(["0:", "0: 0-0 0-1", "1: 0-0 1-1", "0: 0-0 1-0"], Layout("m b c", "b a", "c a", "a"));

    [Fact]
    public void Merge_with_three_parents() =>
        Assert.Equal(["0:", "0: 0-0 0-1 0-2", "1: 0-0 1-1 2-2", "2: 0-0 1-1 2-2", "0: 0-0 1-0 2-0"],
            Layout("m b c d", "b a", "c a", "d a", "a"));

    [Fact]
    public void Merge_with_a_parent_that_another_branch_leads_to() =>
        Assert.Equal(["0:", "1: 0-0", "0: 0-0 1-1 1-0", "1: 0-0 1-1"], Layout("x a", "m b a", "a r", "b"));

    [Fact]
    public void Parent_that_follows_at_once_and_is_shared() =>
        Assert.Equal(["0:", "1: 0-0", "0: 0-0 1-0"], Layout("x a", "y a", "a"));

    [Fact]
    public void Branches_that_end_make_room() =>
        Assert.Equal(["0:", "1: 0-0", "1: 0-0", "0: 0-0 1-1"], Layout("a z", "b", "c y", "z"));

    [Fact]
    public void Parent_that_came_too_early_gets_no_endless_line() =>
        Assert.Equal(["0:", "0:", "0: 0-0"], Layout("a", "b a c", "c"));

    [Fact]
    public void Children_come_first_also_with_wrong_dates()
    {
        static IReadOnlyList<GitCommit> Commits(params string[] commits) =>
            [.. commits.Select(c => c.Split(' ')).Select(c => new GitCommit(c[0], c[1..], "", "", default, ""))];
        static string Order(params string[] commits) => string.Join(' ', GitReader.ChildrenFirst(Commits(commits)).Select(c => c.Id));

        Assert.Equal("m c b a", Order("m b c", "c a", "b a", "a"));
        Assert.Equal("y x b a", Order("a", "y b", "x b", "b a"));
        Assert.Equal("d c b", Order("b elsewhere", "c b b", "d c"));
    }

    [Fact]
    public void Crossing_branches_and_wide_histories_lose_no_line()
    {
        // 40 branches with merges between them, always the same ones.
        var random = new Random(5);
        var ids = Enumerable.Range(0, 2000).Select(i => $"c{i}").ToList();
        var commits = ids.Select((id, i) => (Id: id, Parents: Enumerable.Range(0, random.Next(5) == 0 ? 3 : 1)
            .Select(_ => i + 1 + random.Next(40)).Where(p => p < ids.Count).Distinct().Select(p => ids[p]).ToArray())).ToList();
        var layout = new GraphLayout();
        var rows = commits.Select(c => layout.Add(c.Id, c.Parents)).ToList();

        // Following the lines down from a commit must lead to exactly its parents.
        var indexes = ids.Index().ToDictionary(i => i.Item, i => i.Index);
        foreach (var (i, commit) in commits.Index())
        {
            foreach (var parent in commit.Parents)
            {
                var (lanes, at) = (new HashSet<int> { rows[i].Lane }, i);
                while (++at <= indexes[parent])
                    lanes = [.. rows[at].Lines.Where(l => lanes.Contains(l.From)).Select(l => l.To)];
                Assert.Contains(rows[indexes[parent]].Lane, lanes);
            }
        }

        Assert.True(rows.Max(r => r.Lane) > 8);
        Assert.All(rows.Skip(1).Zip(rows), p => Assert.All(p.First.Lines, l => Assert.True(l.From >= 0 && l.To >= 0)));
    }
}
