using System.Security.AccessControl;
using System.Security.Principal;
using Fex.Core.Folders;

namespace Fex.Core.Tests.Folders;

public sealed class DiskFolderReaderTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Reads_details_without_opening_files()
    {
        var path = _temp.File("a.txt", "12345");
        _temp.Folder("sub");
        using var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var items = new DiskFolderReader().Read(_temp.Location, default).SelectMany(b => b).OrderBy(i => i.Name).ToList();

        Assert.Equal(["a.txt", "sub"], items.Select(i => i.Name));
        Assert.Equal(5, items[0].Size);
        Assert.Equal(path, items[0].Path);
        Assert.False(items[0].IsFolder);
        Assert.Equal(File.GetLastWriteTime(path), items[0].Modified);
        Assert.True(items[1].IsFolder);
    }

    [Fact]
    public void First_batch_is_small_and_arrives_before_the_rest_is_read()
    {
        for (var i = 0; i < 25; i++)
            _temp.File($"{i}.txt");

        var sizes = new DiskFolderReader(firstBatchSize: 5, batchSize: 10)
            .Read(_temp.Location, default).Select(b => b.Count);

        Assert.Equal([5, 10, 10], sizes);
    }

    [Fact]
    public void Single_item_matches_the_listing()
    {
        _temp.File("a.txt", "123");
        _temp.Folder("sub");

        foreach (var item in new DiskFolderReader().Read(_temp.Location, default).SelectMany(b => b))
            Assert.Equal(item, DiskFolderReader.ReadItem(_temp.Location, item.Name));
        Assert.Null(DiskFolderReader.ReadItem(_temp.Location, "missing"));
    }

    [Fact]
    public void Missing_folder()
    {
        var error = Read(_temp.Path + @"\missing");

        Assert.Equal(UnavailableReason.NotFound, error.Reason);
        Assert.Contains(@"\missing", error.Message);
    }

    [Fact]
    public void File_instead_of_a_folder() =>
        Assert.Equal(UnavailableReason.NotFound, Read(_temp.File("a.txt")).Reason);

    [Fact]
    public void Denied_folder()
    {
        var denied = new DirectoryInfo(_temp.Folder("denied").Path);
        var rule = new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var security = denied.GetAccessControl();
        security.AddAccessRule(rule);
        denied.SetAccessControl(security);
        try
        {
            Assert.Equal(UnavailableReason.AccessDenied, Read(denied.FullName).Reason);
        }
        finally
        {
            security.RemoveAccessRule(rule);
            denied.SetAccessControl(security);
        }
    }

    [Fact]
    public void Stops_when_cancelled()
    {
        for (var i = 0; i < 10; i++)
            _temp.File($"{i}.txt");
        using var cancellation = new CancellationTokenSource();
        using var batches = new DiskFolderReader(2, 2).Read(_temp.Location, cancellation.Token).GetEnumerator();
        Assert.True(batches.MoveNext());

        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => batches.MoveNext());
    }

    private static FolderUnavailableException Read(string path) => Assert.Throws<FolderUnavailableException>(() =>
        new DiskFolderReader()
            .Read((Core.Locations.FolderLocation)Core.Locations.LocationParser.FromPath(path), default).Count());
}
