using System.Text.Json;

namespace Fex.Core.Claude;

/// <summary>The most urgent one comes first.</summary>
public enum ClaudeState
{
    NeedsUser,
    Working,
    Finished,

    /// <summary>It waits for the next message, or its state is not known to this app.</summary>
    Ready,
    NotRunning,
}

/// <summary>A session of Claude Code on this computer, however it was started.</summary>
/// <param name="Key">Stays the same as long as the session exists.</param>
/// <param name="Id">What the commands of Claude Code call it. Null unless it can be opened and stopped.</param>
/// <param name="WaitingFor">In words, if it needs the user and the reason is known.</param>
public sealed record ClaudeSession(string Key, string? Id, string Name, string Folder, ClaudeState State, string? WaitingFor = null)
{
    public bool IsBackground => Id is not null;

    public bool IsRunning => State != ClaudeState.NotRunning;

    /// <summary>Reads what "claude agents --json" has printed. Null if that is no list, as when the feature is turned off.</summary>
    public static IReadOnlyList<ClaudeSession>? Parse(string output)
    {
        try
        {
            using var document = JsonDocument.Parse(output);
            return document.RootElement.ValueKind == JsonValueKind.Array
                ? [.. document.RootElement.EnumerateArray().Select(Read).OfType<ClaudeSession>()]
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ClaudeSession? Read(JsonElement entry)
    {
        if (Text(entry, "cwd") is not { } folder || Text(entry, "kind") is not { } kind)
            return null;
        var id = Text(entry, "id");
        var pid = entry.TryGetProperty("pid", out var number) && number.ValueKind == JsonValueKind.Number ? number.GetRawText() : null;
        if ((Text(entry, "sessionId") ?? id ?? pid) is not { } key)
            return null;
        var (status, progress) = (Text(entry, "status"), Text(entry, "state"));
        var state = pid is null ? ClaudeState.NotRunning
            : status == "waiting" || progress == "blocked" ? ClaudeState.NeedsUser
            : status == "busy" || progress == "working" ? ClaudeState.Working
            : progress == "done" ? ClaudeState.Finished
            : ClaudeState.Ready;

        // Until the first prompt, Claude Code calls a session by its id.
        var name = Text(entry, "name") is { } given && given != id ? given : NameOf(folder);
        var waitingFor = state != ClaudeState.NeedsUser ? null : Text(entry, "waitingFor") switch
        {
            "permission prompt" or "sandbox request" => "waiting for permission",
            "input needed" => "has a question",
            _ => null,
        };
        return new(key, kind == "background" && IsSafe(id) ? id : null, name, folder, state, waitingFor);
    }

    /// <summary>Null if there is none, or nothing but spaces. Always a single line.</summary>
    private static string? Text(JsonElement entry, string name)
    {
        if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            return null;
        var text = string.Concat(value.GetString()!.Select(c => char.IsControl(c) ? ' ' : c)).Trim();
        return text.Length == 0 ? null : text;
    }

    private static string NameOf(string folder) => Path.GetFileName(folder.TrimEnd('\\', '/')) is { Length: > 0 } name ? name : folder;

    /// <summary>It becomes an argument of a program, so it must not look like an option or contain anything special.</summary>
    internal static bool IsSafe(string? id) =>
        id is { Length: > 0 } && id[0] != '-' && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
