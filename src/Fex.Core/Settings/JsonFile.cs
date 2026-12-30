using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace Fex.Core.Settings;

/// <summary>One JSON file that is always either the old or the new version, never half written.</summary>
public sealed class JsonFile<T>(string path, JsonTypeInfo<T> type)
    where T : class, new()
{
    public string BackupPath => path + ".bad";

    /// <summary>
    /// Returns defaults if there is no file, and for entries that are missing or null, because an earlier version did not have
    /// them yet. A file that cannot be understood is kept as a backup.
    /// </summary>
    public T Load()
    {
        try
        {
            using var stream = File.OpenRead(path);
            var saved = JsonNode.Parse(stream) as JsonObject ?? throw new JsonException("Not an object.");

            // The serializer sets missing entries to null or zero instead of leaving their defaults.
            var complete = JsonSerializer.SerializeToNode(new T(), type)!.AsObject();
            Complete(complete, saved);
            return complete.Deserialize(type) ?? new T();
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
            TryDo(() => File.Move(path, BackupPath, overwrite: true));
            return new T();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new T();
        }
    }

    private static void Complete(JsonObject defaults, JsonObject saved)
    {
        foreach (var (name, value) in saved)
        {
            if (value is JsonObject group && defaults[name] is JsonObject defaultGroup)
                Complete(defaultGroup, group);
            else if (value is not null)
                defaults[name] = value.DeepClone();
        }
    }

    /// <summary>Returns false if the file could not be written.</summary>
    public bool Save(T value)
    {
        var temporary = path + ".tmp";
        return TryDo(() =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var stream = File.Create(temporary))
            {
                JsonSerializer.Serialize(stream, value, type);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
        });
    }

    private static bool TryDo(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
