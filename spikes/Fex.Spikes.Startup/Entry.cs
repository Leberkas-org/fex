using System.IO.Enumeration;

namespace Fex.Spikes.Startup;

internal sealed record Entry(string Name, long Size, DateTimeOffset Modified, FileAttributes Attributes);

internal static class FolderReader
{
    /// <summary>Reads a folder and hands over a small first batch, then larger ones.</summary>
    public static void Read(string folder, Action<IReadOnlyList<Entry>> onBatch)
    {
        var entries = new FileSystemEnumerable<Entry>(
            folder,
            static (ref FileSystemEntry e) => new Entry(e.FileName.ToString(), e.Length, e.LastWriteTimeUtc, e.Attributes),
            new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false });

        var limit = 200;
        var batch = new List<Entry>(limit);
        foreach (var entry in entries)
        {
            batch.Add(entry);
            if (batch.Count < limit) continue;
            onBatch(batch);
            limit = 10_000;
            batch = new List<Entry>(limit);
        }

        if (batch.Count > 0) onBatch(batch);
    }
}
