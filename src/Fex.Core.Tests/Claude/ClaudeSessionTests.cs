using Fex.Core.Claude;

namespace Fex.Core.Tests.Claude;

public sealed class ClaudeSessionTests
{
    /// <summary>Recorded with Claude Code 2.1.358, with other names and folders.</summary>
    private const string Recorded = """
        [
          {"pid": 1, "id": "24642fde", "cwd": "D:\\repo", "kind": "background", "startedAt": 1, "sessionId": "24642fde-a", "name": "24642fde", "status": "idle", "state": "blocked"},
          {"pid": 2, "id": "b", "cwd": "D:\\repo", "kind": "background", "startedAt": 1, "sessionId": "b-b", "name": "Append", "status": "busy", "state": "working"},
          {"pid": 3, "id": "c", "cwd": "D:\\repo", "kind": "background", "startedAt": 1, "sessionId": "c-c", "name": "Ask", "status": "waiting", "state": "blocked", "waitingFor": "input needed"},
          {"pid": 4, "id": "d", "cwd": "D:\\repo", "kind": "background", "startedAt": 1, "sessionId": "d-d", "name": "Done", "status": "idle", "state": "done"},
          {"id": "e", "cwd": "D:\\repo", "kind": "background", "startedAt": 1, "sessionId": "e-e", "name": "Stopped", "state": "stopped"},
          {"id": "f", "cwd": "D:\\repo", "kind": "background", "startedAt": 1, "sessionId": "f-f", "name": "Old question", "state": "blocked"},
          {"pid": 5, "cwd": "D:\\repo", "kind": "interactive", "startedAt": 1, "sessionId": "g-g", "name": "Login", "status": "busy"},
          {"pid": 6, "cwd": "D:\\repo", "kind": "interactive", "startedAt": 1, "sessionId": "h-h", "name": "Notes", "status": "idle"}
        ]
        """;

    private static ClaudeSession One(string json) => Assert.Single(ClaudeSession.Parse($"[{json}]")!);

    [Fact]
    public void Recorded_states()
    {
        var sessions = ClaudeSession.Parse(Recorded)!;
        Assert.Equal(
            [
                ClaudeState.NeedsUser, ClaudeState.Working, ClaudeState.NeedsUser, ClaudeState.Finished, ClaudeState.NotRunning, ClaudeState.NotRunning,
                ClaudeState.Working, ClaudeState.Ready,
            ],
            sessions.Select(s => s.State));
        Assert.Equal(["repo", "Append", "Ask", "Done", "Stopped", "Old question", "Login", "Notes"], sessions.Select(s => s.Name));
        Assert.Equal([true, true, true, true, true, true, false, false], sessions.Select(s => s.IsBackground));
        Assert.Equal((null, "has a question"), (sessions[0].WaitingFor, sessions[2].WaitingFor));
    }

    [Theory]
    [InlineData("'claude agents --json' is disabled by CLAUDE_CODE_DISABLE_AGENT_VIEW.")]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("[{\"cwd\":")]
    public void What_is_no_list_gives_nothing(string output) => Assert.Null(ClaudeSession.Parse(output));

    [Fact]
    public void Unknown_and_wrong_values_spoil_only_their_entry()
    {
        var sessions = ClaudeSession.Parse("""
            [1, null, {"cwd": 5, "kind": "background"}, {"kind": "background", "sessionId": "a"}, {"cwd": "C:\\", "kind": "interactive"},
             {"pid": 1, "cwd": "C:\\", "kind": "orbital", "id": "x", "sessionId": "s", "status": "dreaming", "state": [], "name": "a\nb\u0007"}]
            """)!;
        Assert.Equal(new ClaudeSession("s", null, "a b", @"C:\", ClaudeState.Ready), Assert.Single(sessions));
    }

    [Fact]
    public void Session_without_a_name_is_called_like_its_folder()
    {
        Assert.Equal("webshop", One("""{"pid":1,"cwd":"D:\\webshop\\","kind":"interactive","name":" "}""").Name);
        Assert.Equal(@"D:\", One("""{"pid":1,"cwd":"D:\\","kind":"interactive"}""").Name);
    }

    [Theory]
    [InlineData("-rf")]
    [InlineData("a b")]
    [InlineData("a;b")]
    [InlineData("a\\\"b")]
    public void Strange_ids_are_not_used(string id) =>
        Assert.False(One($$"""{"pid":1,"cwd":"D:\\a","kind":"background","sessionId":"s","id":"{{id}}"}""").IsBackground);
}
