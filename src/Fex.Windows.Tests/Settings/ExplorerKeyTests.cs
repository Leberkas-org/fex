using System.Security.AccessControl;
using System.Security.Principal;
using Fex.Core.Settings;
using Fex.Windows.Settings;
using Microsoft.Win32;

namespace Fex.Windows.Tests.Settings;

/// <summary>Uses a key of its own, so Windows+E of this computer is never changed.</summary>
public sealed class ExplorerKeyTests : IDisposable
{
    private const string Program = @"C:\Users\Sam Grün\fex\current\fex.exe";
    private const string Command = @"\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}\shell\OpenNewWindow\command";

    private readonly string _classes = $@"Software\fex-tests-{Guid.NewGuid():N}";
    private readonly ExplorerKey _key;

    public ExplorerKeyTests()
    {
        _key = new ExplorerKey(Program, _classes);
        Registry.CurrentUser.CreateSubKey(_classes).Dispose();
    }

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_classes, throwOnMissingSubKey: false);

    private void Write(string? command, string? handler)
    {
        using var key = Registry.CurrentUser.CreateSubKey(_classes + Command);
        if (command is not null)
            key.SetValue(null, command);
        if (handler is not null)
            key.SetValue("DelegateExecute", handler);
    }

    private object? Value(string? name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(_classes + Command);
        return key?.GetValue(name);
    }

    [Fact]
    public void Taking_and_returning_leaves_nothing_behind()
    {
        Assert.Equal(new(ExplorerKeyOwner.Windows), _key.Read());

        Assert.Null(_key.Set(true));
        Assert.Equal(new(ExplorerKeyOwner.App), _key.Read());
        Assert.Equal($"\"{Program}\"", Value(null));
        Assert.Equal("", Value("DelegateExecute"));

        Assert.Null(_key.Set(false));
        Assert.Equal(new(ExplorerKeyOwner.Windows), _key.Read());
        using var classes = Registry.CurrentUser.OpenSubKey(_classes)!;
        Assert.Empty(classes.GetSubKeyNames());
    }

    [Theory]
    [InlineData(null, "", ExplorerKeyOwner.Windows, null)]
    [InlineData("\"" + Program + "\"", null, ExplorerKeyOwner.Windows, null)]
    [InlineData("\"" + Program + "\"", "{11dbb47c-a525-400b-9e80-a54615a090c0}", ExplorerKeyOwner.Windows, null)]
    [InlineData("\"" + Program + "\"", "", ExplorerKeyOwner.App, null)]
    [InlineData(@"""c:\users\sam grün\FEX\Current\fex.EXE"" ""%1""", "", ExplorerKeyOwner.App, null)]
    [InlineData(@"C:\Program Files\Files\Files.exe -new", "", ExplorerKeyOwner.Other, "Files.exe")]
    [InlineData(@"""D:\other\fex.exe""", "", ExplorerKeyOwner.Other, "fex.exe")]
    [InlineData("nonsense", "", ExplorerKeyOwner.Other, "nonsense")]
    public void State(string? command, string? handler, ExplorerKeyOwner owner, string? program)
    {
        Write(command, handler);
        Assert.Equal(new(owner, program), _key.Read());
    }

    [Fact]
    public void Another_program_is_only_replaced_when_turned_on()
    {
        Write(@"""C:\Files.exe""", "");
        Assert.Null(_key.Set(false));
        Assert.Equal(@"""C:\Files.exe""", Value(null));

        Assert.Null(_key.Set(true));
        Assert.Equal(new(ExplorerKeyOwner.App), _key.Read());
    }

    [Fact]
    public void Values_of_others_beside_the_command_stay()
    {
        const string shell = @"\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}\shell";
        Assert.Null(_key.Set(true));
        using (var key = Registry.CurrentUser.OpenSubKey(_classes + shell, writable: true)!)
            key.SetValue("other", "1");

        Assert.Null(_key.Set(false));

        using var left = Registry.CurrentUser.OpenSubKey(_classes + shell)!;
        Assert.Equal("1", left.GetValue("other"));
        Assert.Empty(left.GetSubKeyNames());
    }

    [Fact]
    public void Refused_change_gives_the_reason()
    {
        var rule = new RegistryAccessRule(
            WindowsIdentity.GetCurrent().User!, RegistryRights.CreateSubKey | RegistryRights.SetValue, AccessControlType.Deny);
        using var key = Registry.CurrentUser.OpenSubKey(
            _classes, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.ChangePermissions | RegistryRights.ReadKey)!;
        var security = key.GetAccessControl();
        security.AddAccessRule(rule);
        key.SetAccessControl(security);
        try
        {
            Assert.NotEmpty(_key.Set(true)!);
            Assert.Equal(new(ExplorerKeyOwner.Windows), _key.Read());
            Assert.Null(_key.Set(false));
        }
        finally
        {
            security.RemoveAccessRule(rule);
            key.SetAccessControl(security);
        }
    }
}
