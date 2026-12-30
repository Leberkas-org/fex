using Fex.Core.Folders;
using Fex.Core.Locations;

namespace Fex.Core.Tests.Folders;

public sealed class DefaultPinsTests
{
    private static FolderLocation Folder(string path) => (FolderLocation)LocationParser.FromPath(path);

    [Fact]
    public void Folders_are_recognized_also_when_missing_or_written_differently()
    {
        var defaults = new DefaultPins(@"C:\Users\none", null, @"D:\Desk\", @"\\server\share\Shots");

        Assert.Equal(FolderSymbol.Person, defaults.ItemFor(Folder(@"c:\users\NONE")).Symbol);
        Assert.Equal(FolderSymbol.Picture, defaults.ItemFor(Folder(@"\\server\share\Shots")).Symbol);
        Assert.Equal(FolderSymbol.None, defaults.ItemFor(Folder(@"D:\Desk")).Symbol);
        Assert.True(defaults.Contains(Folder(@"D:\Desk")));
        Assert.False(defaults.Contains(Folder(@"C:\Users")));
        Assert.False(DefaultPins.None.Contains(Folder(@"C:\")));
    }
}
