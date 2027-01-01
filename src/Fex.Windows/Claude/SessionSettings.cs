using System.Text;
using System.Text.Json;

namespace Fex.Windows.Claude;

/// <summary>
/// A file with settings for the sessions that this app starts. They work in the opened folder instead of a copy of the repository,
/// and report when their state changes. The settings of the user stay as they are and apply as well.
/// </summary>
/// <param name="appData">The folder that programs know as APPDATA.</param>
/// <param name="name">Of this app's folder in it. Must not contain characters that are special for the Command Prompt.</param>
public sealed class SessionSettings(string appData, string name)
{
    private const string Signal = "claude-signal";

    private static readonly string[] Events = ["SessionStart", "UserPromptSubmit", "PermissionRequest", "Notification", "Stop", "StopFailure", "Interrupt", "SessionEnd"];

    public string FilePath { get; } = Path.Combine(appData, name, "claude-settings.json");

    /// <summary>Sessions write to it.</summary>
    public string SignalPath { get; } = Path.Combine(appData, name, Signal);

    /// <summary>
    /// The Command Prompt puts in the folder after it has read the command, so nothing in its name can become a part of that. There
    /// are no quotes, which would be changed on the way.
    /// </summary>
    internal IReadOnlyList<string> SignalArguments { get; } = ["/d", "/v:on", "/c", $@"echo.>!APPDATA!\{name}\{Signal}"];

    /// <summary>Writes the file unless it is there already.</summary>
    public void Write()
    {
        var text = Create();
        if (File.Exists(FilePath) && File.ReadAllText(FilePath) == text)
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, text);
    }

    private string Create()
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new() { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteStartObject("worktree");
            json.WriteString("bgIsolation", "none");
            json.WriteEndObject();
            json.WriteStartObject("hooks");
            foreach (var name in Events)
                WriteHook(json, name);
            json.WriteEndObject();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private void WriteHook(Utf8JsonWriter json, string name)
    {
        json.WriteStartArray(name);
        json.WriteStartObject();
        json.WriteStartArray("hooks");
        json.WriteStartObject();
        json.WriteString("type", "command");
        json.WriteString("command", Path.Combine(Environment.SystemDirectory, "cmd.exe"));
        json.WriteStartArray("args");
        foreach (var argument in SignalArguments)
            json.WriteStringValue(argument);
        json.WriteEndArray();
        json.WriteBoolean("async", true);
        json.WriteNumber("timeout", 10);
        json.WriteEndObject();
        json.WriteEndArray();
        json.WriteEndObject();
        json.WriteEndArray();
    }
}
