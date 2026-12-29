using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Fex.Core.Settings;

/// <summary>One JSON file that is always either the old or the new version, never half written.</summary>
public sealed class JsonFile<T>(string path, JsonTypeInfo<T> type)
    where T : class, new()
{
    public string BackupPath => path + ".bad";

    /// <summary>Returns defaults if there is no file. A file that cannot be understood is kept as a backup.</summary>
    public T Load()
    {
        try
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize(stream, type) ?? new T();
        }
        catch (JsonException)
        {
            TryDo(() => File.Move(path, BackupPath, overwrite: true));
            return new T();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new T();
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
