using Fex.Windows.Startup;
using Microsoft.Win32;

namespace Fex.Windows.Tests.Startup;

/// <summary>Uses a key of its own, so the search path of this computer is never changed.</summary>
public sealed class CommandPathTests : IDisposable
{
    private const string Folder = @"C:\Users\Sam Grün\fex\current";

    private readonly string _environment = $@"Software\fex-tests-{Guid.NewGuid():N}";
    private readonly RegistryKey _key;
    private readonly CommandPath _path;

    public CommandPathTests()
    {
        _key = Registry.CurrentUser.CreateSubKey(_environment);
        _path = new CommandPath(Folder, _environment);
    }

    public void Dispose()
    {
        _key.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_environment, throwOnMissingSubKey: false);
    }

    private object? Value => _key.GetValue("Path", null, RegistryValueOptions.DoNotExpandEnvironmentNames);

    [Theory]
    [InlineData(@"C:\a;%USERPROFILE%\bin", @"C:\a;%USERPROFILE%\bin;" + Folder)]
    [InlineData(@"C:\a;", @"C:\a;" + Folder)]
    [InlineData(@"C:\a;;C:\b", @"C:\a;;C:\b;" + Folder)]
    public void Adding_and_removing_keeps_the_rest(string before, string after)
    {
        foreach (var kind in new[] { RegistryValueKind.ExpandString, RegistryValueKind.String })
        {
            _key.SetValue("Path", before, kind);
            _path.Add();
            _path.Add();
            Assert.Equal(after, Value);
            Assert.Equal(kind, _key.GetValueKind("Path"));
            _path.Remove();
            Assert.Equal(before.TrimEnd(';'), Value);
            Assert.Equal(kind, _key.GetValueKind("Path"));
        }
    }

    [Fact]
    public void User_without_a_path_gets_one_and_loses_it_again()
    {
        _path.Add();
        Assert.Equal(Folder, Value);
        Assert.Equal(RegistryValueKind.ExpandString, _key.GetValueKind("Path"));
        _path.Remove();
        Assert.Null(Value);
    }

    [Theory]
    [InlineData(@"c:\users\sam grün\FEX\current\;C:\b")]
    [InlineData("\"" + Folder + "\";C:\\b")]
    public void Folder_is_recognized_however_it_is_written(string path)
    {
        _key.SetValue("Path", path);
        _path.Add();
        Assert.Equal(path, Value);
        _path.Remove();
        Assert.Equal(@"C:\b", Value);
    }

    [Fact]
    public void Path_that_does_not_name_the_folder_is_not_touched()
    {
        _key.SetValue("Path", @"C:\a;" + Folder + @"\more;");
        _path.Remove();
        Assert.Equal(@"C:\a;" + Folder + @"\more;", Value);
        _key.SetValue("Path", 1);
        _path.Add();
        Assert.Equal(1, Value);
    }
}
