using System.IO.Enumeration;
using Fex.Core.Locations;

namespace Fex.Core.Folders;

/// <summary>Reads real folders. Gets all details from the directory listing itself, without opening any file.</summary>
public sealed class DiskFolderReader(int firstBatchSize = 200, int batchSize = 5000)
{
    private static readonly EnumerationOptions Options = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
        ReturnSpecialDirectories = false,
    };

    public IEnumerable<IReadOnlyList<FolderItem>> Read(FolderLocation folder, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();

        using var entries = Guard(folder, () => new FileSystemEnumerable<FolderItem>(folder.Path, ToItem, Options).GetEnumerator());

        var batch = new List<FolderItem>(firstBatchSize);
        var limit = firstBatchSize;
        var started = Environment.TickCount64;
        while (Guard(folder, entries.MoveNext))
        {
            cancellation.ThrowIfCancellationRequested();
            batch.Add(entries.Current);

            // A slow share must not hold back items that have already arrived.
            if (batch.Count < limit && Environment.TickCount64 - started < 250)
                continue;

            yield return batch;
            batch = new List<FolderItem>(batchSize);
            limit = batchSize;
            started = Environment.TickCount64;
        }

        if (batch.Count > 0)
            yield return batch;
    }

    /// <summary>Current details of a single entry, or null if it no longer exists.</summary>
    public static FolderItem? ReadItem(FolderLocation folder, string name)
    {
        try
        {
            var path = Path.Combine(folder.Path, name);
            FileSystemInfo info = new FileInfo(path);
            var attributes = info.Attributes;
            if ((int)attributes == -1)
                return null;
            var size = (attributes & FileAttributes.Directory) != 0 ? 0 : ((FileInfo)info).Length;
            return new FolderItem(name, path, attributes, size, info.LastWriteTime);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static FolderItem ToItem(ref FileSystemEntry entry) => new(
        entry.FileName.ToString(),
        entry.ToFullPath(),
        entry.Attributes,
        entry.IsDirectory ? 0 : entry.Length,
        entry.LastWriteTimeUtc.LocalDateTime);

    private static T Guard<T>(FolderLocation folder, Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw Translate(folder, e);
        }
    }

    private static FolderUnavailableException Translate(FolderLocation folder, Exception e) => e switch
    {
        UnauthorizedAccessException => new(
            UnavailableReason.AccessDenied, $"You don't have permission to open '{folder.Path}'.", e),
        DirectoryNotFoundException or FileNotFoundException or DriveNotFoundException => new(
            UnavailableReason.NotFound, $"'{folder.Path}' could not be found.", e),
        _ when File.Exists(folder.Path) => new(
            UnavailableReason.NotFound, $"'{folder.Path}' is not a folder.", e),
        // ERROR_BAD_NETPATH and ERROR_BAD_NET_NAME
        { HResult: unchecked((int)0x80070035) or unchecked((int)0x80070043) } => new(
            UnavailableReason.NotFound, $"'{folder.Path}' could not be found on the network.", e),
        _ => new(UnavailableReason.Unreachable, $"'{folder.Path}' is not available. {e.Message}", e),
    };
}
