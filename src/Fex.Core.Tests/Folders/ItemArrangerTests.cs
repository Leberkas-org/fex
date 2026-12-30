using System.Globalization;
using Fex.Core.Folders;

namespace Fex.Core.Tests.Folders;

public sealed class ItemArrangerTests
{
    /// <summary>Close to the Windows comparison, which has its own tests in Fex.Windows.Tests.</summary>
    public static readonly IComparer<string> Names = StringComparer.Create(
        CultureInfo.InvariantCulture, CompareOptions.NumericOrdering | CompareOptions.IgnoreCase);

    private static readonly FolderItem[] Items =
    [
        File("file10.txt", 5, 1),
        File("file2.txt", 9, 3),
        File("Annual Report.doc", 1, 2),
        Folder("zoo", 4),
        Folder("folder10", 5),
        Folder("folder9", 6),
    ];

    private readonly ItemArranger _arranger = new(Names, new ExtensionNames());

    public sealed class ExtensionNames : IFileTypeNames
    {
        public string GetTypeName(FolderItem item) => item.IsFolder ? "File folder" : item.Extension;
    }

    public static FolderItem File(string name, long size = 0, int day = 1, FileAttributes attributes = FileAttributes.Normal) =>
        new(name, @"C:\x\" + name, attributes, size, new DateTime(2026, 1, day));

    public static FolderItem Folder(string name, int day = 1) => File(name, 0, day, FileAttributes.Directory);

    [Theory]
    [InlineData(SortColumn.Name, false, "folder9 folder10 zoo Annual_Report.doc file2.txt file10.txt")]
    [InlineData(SortColumn.Name, true, "zoo folder10 folder9 file10.txt file2.txt Annual_Report.doc")]
    [InlineData(SortColumn.Modified, false, "zoo folder10 folder9 file10.txt Annual_Report.doc file2.txt")]
    [InlineData(SortColumn.Modified, true, "file2.txt Annual_Report.doc file10.txt folder9 folder10 zoo")]
    [InlineData(SortColumn.Size, false, "folder9 folder10 zoo Annual_Report.doc file10.txt file2.txt")]
    [InlineData(SortColumn.Size, true, "file2.txt file10.txt Annual_Report.doc zoo folder10 folder9")]
    [InlineData(SortColumn.Type, false, "folder9 folder10 zoo Annual_Report.doc file2.txt file10.txt")]
    [InlineData(SortColumn.Type, true, "file10.txt file2.txt Annual_Report.doc zoo folder10 folder9")]
    public void Sorts(SortColumn column, bool descending, string expected) =>
        Assert.Equal(
            expected,
            string.Join(' ', Arrange(Arrangement.Default with { Sort = new(column, descending) }).Select(n => n.Replace(' ', '_'))));

    [Theory]
    [InlineData("report", "Annual Report.doc")]
    [InlineData("FILE1", "file10.txt")]
    [InlineData("nothing", "")]
    public void Filters_by_name_ignoring_case(string filter, string expected) =>
        Assert.Equal(expected, string.Join(' ', Arrange(Arrangement.Default with { Filter = filter })));

    [Fact]
    public void Protected_items_are_never_shown()
    {
        FolderItem[] items =
        [
            File("normal"),
            File("hidden", attributes: FileAttributes.Hidden),
            File("system", attributes: FileAttributes.System),
            File("protected", attributes: FileAttributes.Hidden | FileAttributes.System),
        ];

        Assert.Equal(["normal", "system"], _arranger.Arrange(items, Arrangement.Default).Select(i => i.Name));
        Assert.Equal(
            ["hidden", "normal", "system"],
            _arranger.Arrange(items, Arrangement.Default with { ShowHidden = true }).Select(i => i.Name));
    }

    [Theory]
    [InlineData("a.txt", false, "a")]
    [InlineData("a.txt", true, "a.txt")]
    [InlineData(".gitignore", false, ".gitignore")]
    [InlineData("a.tar.gz", false, "a.tar")]
    public void Display_name(string name, bool showExtension, string expected) =>
        Assert.Equal(expected, File(name).DisplayName(showExtension));

    private IEnumerable<string> Arrange(Arrangement arrangement) =>
        _arranger.Arrange(Items, arrangement).Select(i => i.Name);
}
