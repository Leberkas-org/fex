using Fex.Core.Git;
using Fex.Core.StatusBar;

namespace Fex.Core.Tests.StatusBar;

public sealed class SegmentTests
{
    private static readonly StatusBarOptions All = new();

    private static readonly GitHead Cart = new("feature/cart", "f9951e4aaaa", "refs/remotes/origin/feature/cart", Ahead: 2, Behind: 1);

    private static StatusBarState State(RepositoryState? repository = null, params Activity[] activities) =>
        new(7, 0, null, null, repository, activities, "412 GB", "1.81 TB", "F:");

    private static RepositoryState Repository(GitHead? head, int changes = 0, int conflicts = 0) => new(@"F:\webshop")
    {
        Head = head,
        Remotes = ["origin"],
        Changes =
        [
            .. Enumerable.Range(0, conflicts).Select(i => new GitChange($"c{i}", GitChangeKind.Conflict)),
            .. Enumerable.Range(0, changes - conflicts).Select(i => new GitChange($"f{i}", GitChangeKind.Changed)),
        ],
    };

    private static string Texts(StatusBarState state, StatusBarOptions? options = null) =>
        string.Join(" | ", Segments.Of(state, options ?? All).Select(s => s.Text));

    private static Segment Only(StatusBarState state, SegmentKind kind) => Segments.Of(state, All).Single(s => s.Kind == kind);

    [Fact]
    public void States_of_a_repository()
    {
        Assert.Equal("7 items | 4 | \u21912 \u21931 | feature/cart | 412 GB free", Texts(State(Repository(Cart, 4))));
        Assert.Equal("7 items | \u2713 | main | 412 GB free", Texts(State(Repository(Cart with { Branch = "main", Ahead = 0, Behind = 0 }))));
        Assert.Equal("7 items | 4 | Pulling 55% | feature/cart | 412 GB free",
            Texts(State(Repository(Cart, 4), new Activity("Pulling", "Receiving objects:  55% (11/20)", null))));
        Assert.Equal("7 items | 2 conflicts | Merging | 4 | \u21912 \u21931 | feature/cart | 412 GB free",
            Texts(State(Repository(Cart, 4, 2) with { Operation = GitOperation.Merge })));
        Assert.Equal("7 items | f9951e4 | 412 GB free", Texts(State(Repository(new GitHead(null, "f9951e4aaaa")))));
        Assert.Equal("7 items | 412 GB free", Texts(State()));
    }

    [Theory]
    [InlineData(1, 3, 5, "1 needs you", "1 Claude session needs you")]
    [InlineData(2, 0, 2, "2 need you", "2 Claude sessions need you")]
    [InlineData(0, 1, 3, "1 working", "1 Claude session working")]
    [InlineData(0, 0, 2, "2 running", "2 Claude sessions running")]
    public void Claude_sessions(int needUser, int working, int running, string text, string name)
    {
        var state = State() with { Sessions = new(needUser, working, running) };
        var segment = Only(state, SegmentKind.Sessions);
        Assert.Equal((text, name), (segment.Text, segment.Name));
        Assert.DoesNotContain(Segments.Of(state, All with { ShowSessions = false }), s => s.Kind == SegmentKind.Sessions);
        Assert.Empty(Segments.Of(state, All with { IsPowerline = false }));
    }

    [Fact]
    public void Order_is_that_of_the_kinds()
    {
        var state = State(Repository(Cart, 4, 2) with { Operation = GitOperation.Rebase }) with { Selected = 1, SelectedSize = "14 KB", Sessions = new(1, 1, 2) };
        var kinds = Segments.Of(state, All).Select(s => s.Kind).ToList();
        Assert.Equal(kinds.Order(), kinds);
        Assert.Equal(Enum.GetValues<SegmentKind>().Except([SegmentKind.Progress]), kinds);
    }

    [Theory]
    [InlineData(null, false, "No upstream", "The branch has no upstream")]
    [InlineData("refs/remotes/origin/x", true, "Upstream gone", "The upstream of the branch no longer exists")]
    public void Branch_without_an_upstream(string? upstream, bool isGone, string text, string name)
    {
        var sync = Only(State(Repository(new GitHead("x", "1", upstream, IsUpstreamGone: isGone))), SegmentKind.Sync);
        Assert.Equal((text, name), (sync.Text, sync.Name));
    }

    [Fact]
    public void Repository_without_a_remote_has_nothing_to_compare() =>
        Assert.Equal("7 items | feature/cart | 412 GB free", Texts(State(Repository(Cart) with { Remotes = [] })));

    [Fact]
    public void Refused_repository_only_says_so()
    {
        var refused = new RepositoryState(@"F:\x") { Refusal = "dubious ownership", Operation = GitOperation.Merge, Changes = [new("a", GitChangeKind.Conflict)] };
        Assert.Equal("7 items | Git refused | 412 GB free", Texts(State(refused)));
        Assert.Equal("Git does not open this repository", Only(State(refused), SegmentKind.Branch).Name);
    }

    [Fact]
    public void Words_instead_of_signs()
    {
        var state = State(Repository(Cart, 4, 1) with { Operation = GitOperation.CherryPick }) with { Items = 1, Selected = 2 };
        Assert.Equal(
            ["1 item", "2 items selected", "1 conflict", "Unfinished cherry-pick", "4 changes", "2 commits ahead, 1 commit behind", "Branch feature/cart", "412 GB of 1.81 TB free on F:"],
            Segments.Of(state, All).Select(s => s.Name));
        var detached = Only(State(Repository(new GitHead(null, "f9951e4aaaa"))), SegmentKind.Branch);
        Assert.Equal(("Commit f9951e4, no branch", false), (detached.Name, detached.IsBranch));
        Assert.Equal("7 items, opening Data...", Only(State() with { Opening = "Data" }, SegmentKind.Items).Name);
    }

    [Fact]
    public void Only_the_free_space_cannot_be_clicked()
    {
        var state = State(Repository(Cart, 4, 1) with { Operation = GitOperation.Revert }, new Activity("Pulling", "", null)) with { Selected = 1 };
        Assert.Equal([SegmentKind.FreeSpace], Segments.Of(state, All).Where(s => s.Hint is null).Select(s => s.Kind));
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("remote: Counting", null)]
    [InlineData("Receiving objects:   7% (1/14)", 7)]
    [InlineData("Resolving deltas: 100% (3/3), done.", 100)]
    [InlineData("1234% odd", null)]
    [InlineData("999%", null)]
    public void Percentage_comes_from_git(string words, int? percent)
    {
        Assert.Equal(percent, Segments.PercentOf(words));
        var segment = Only(State(null, new Activity("Cloning fex", words, null)), SegmentKind.Progress);
        Assert.Equal(percent is null ? "Cloning fex..." : $"Cloning fex {percent}%", segment.Text);
        Assert.Equal(percent / 100.0, segment.Progress);
    }

    [Fact]
    public void Several_commands_are_counted()
    {
        var two = State(Repository(Cart), new Activity("Fetching", "10%", null), new Activity("Cloning fex", "20%", null));
        var segment = Only(two, SegmentKind.Progress);
        Assert.Equal(("2 running", (double?)null), (segment.Text, segment.Progress));
        Assert.DoesNotContain(Segments.Of(two, All), s => s.Kind == SegmentKind.Sync);
    }

    [Fact]
    public void Options_leave_segments_out()
    {
        var state = State(Repository(Cart, 4, 2) with { Operation = GitOperation.Merge }) with { Selected = 1 };
        void Leaves(StatusBarOptions options, params SegmentKind[] kinds) =>
            Assert.Equal(kinds, Segments.Of(state, All).Select(s => s.Kind).Except(Segments.Of(state, options).Select(s => s.Kind)));
        Leaves(All with { ShowSelection = false }, SegmentKind.Selection);
        Leaves(All with { ShowChanges = false }, SegmentKind.Conflicts, SegmentKind.Changes);
        Leaves(All with { ShowOperation = false }, SegmentKind.Operation);
        Leaves(All with { ShowSync = false }, SegmentKind.Sync);
        Leaves(All with { ShowFreeSpace = false }, SegmentKind.FreeSpace);
        Leaves(All with { BranchPlace = BranchPlace.CommandBar }, SegmentKind.Branch);
        Leaves(All with { BranchPlace = BranchPlace.Both });
        Assert.Empty(Segments.Of(state, All with { IsPowerline = false }));

        // Without the progress, ahead and behind stays.
        var running = state with { Activities = [new Activity("Pulling", "", null)] };
        Assert.Contains(Segments.Of(running, All with { ShowProgress = false }), s => s.Kind == SegmentKind.Sync);
    }
}
