using System.Diagnostics;
using Fex.Core.Navigation;
using Fex.Windows.Interop;
using Fex.Windows.JumpList;

namespace Fex.Windows.Tests.JumpList;

public sealed class FolderLinkTests
{
    private static readonly string Long = @"C:\" + string.Join('\\', Enumerable.Repeat(new string('x', 200), 10)) + @"\Ende";

    public static TheoryData<string, string> Folders => new()
    {
        { @"C:\Program Files\A folder", "A folder" },
        { @"C:\Users\Jürgen Groß\Ärger & Söhne (50 %), 100% %nothing%", "Ärger & Söhne (50 %), 100% %nothing%" },
        { @"D:\", "D:" },
        { @"\\192.0.2.1\share", "share" },
        { @"\\192.0.2.1\share\日本 '1'", "日本 '1'" },
        { Long, "Ende" },
    };

    private static FolderLocation Folder(string path) => (FolderLocation)LocationParser.FromPath(path);

    [Theory]
    [MemberData(nameof(Folders))]
    public unsafe void Everything_can_be_read_back(string path, string name)
    {
        var folder = Folder(path);
        var link = FolderLink.To(folder, Environment.ProcessPath!);
        var buffer = stackalloc char[1000];

        Assert.Equal(folder.DisplayName, FolderLink.TitleOf(link));
        Assert.StartsWith(name, folder.DisplayName);
        Assert.Equal(folder.Path, FolderLink.PathOf(link));

        link.GetDescription(buffer, 1000);
        var tooltip = new string(buffer);
        Assert.True(tooltip.Length <= FolderLink.MaxTooltip);
        if (path == Long)
            Assert.EndsWith(@"xxx\Ende", tooltip);
        else
            Assert.Equal(folder.Path, tooltip);

        link.GetPath(buffer, 1000, 0, 0);
        Assert.Equal(Environment.ProcessPath!, new string(buffer), ignoreCase: true);
        link.GetIconLocation(buffer, 1000, out _);
        Assert.True(File.Exists(Environment.ExpandEnvironmentVariables(new string(buffer))));
    }

    [Theory]
    [InlineData(@"C:\a b", @"""C:\a b""")]
    [InlineData(@"D:\", @"""D:\\""")]
    [InlineData(@"\\?\x\\", @"""\\?\x\\\\""")]
    public void Quotes(string path, string argument)
    {
        Assert.Equal(argument, FolderLink.Quote(path));
        Assert.Equal(path, FolderLink.Unquote(argument));
    }

    [Fact]
    public async Task Arguments_reach_a_program_unchanged()
    {
        using var temp = new Fex.Core.Tests.TempFolder();
        var script = temp.File("args.ps1", "[IO.File]::WriteAllLines(\"$PSScriptRoot\\out.txt\", [string[]]$args)");
        string[] paths = [.. Folders.Select(f => Folder(f.Data.Item1).Path)];
        using var process = Process.Start(new ProcessStartInfo("powershell.exe")
        {
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" {string.Join(' ', paths.Select(FolderLink.Quote))}",
            CreateNoWindow = true,
        })!;
        await process.WaitForExitAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        Assert.Equal(paths, File.ReadAllLines(Path.Combine(temp.Path, "out.txt")));
    }
}
