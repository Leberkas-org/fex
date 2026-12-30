using System.Runtime.CompilerServices;
using Fex.Core.Tests;
using Fex.Windows.Programs;
using Microsoft.Win32;

namespace Fex.Windows.Tests.Programs;

public sealed class VsCodeTests : IDisposable
{
    private const string Out = "FEX_TEST_STAND_IN";

    private const string AppPath = @"Software\Microsoft\Windows\CurrentVersion\App Paths\Code.exe";
    private const string Command = @"Software\Classes\Applications\Code.exe\shell\open\command";

    private readonly TempFolder _temp = new();
    private readonly Dictionary<(RegistryHive, string), string> _registry = [];

    public void Dispose() => _temp.Dispose();

    /// <summary>
    /// Makes this program its own harmless stand-in for VS Code: with the variable set, it only writes down how it was started.
    /// </summary>
    [ModuleInitializer]
    internal static void StandIn()
    {
        if (Environment.GetEnvironmentVariable(Out) is not { Length: > 0 } file)
            return;
        try
        {
            var variables = Environment.GetEnvironmentVariables().Keys.Cast<string>()
                .Where(n => n.StartsWith("VSCODE_", StringComparison.OrdinalIgnoreCase) || n.StartsWith("ELECTRON_", StringComparison.Ordinal));
            File.WriteAllLines(file + ".part",
                [Environment.CurrentDirectory, string.Join(' ', variables), .. Environment.GetCommandLineArgs().Skip(1)]);
            File.Move(file + ".part", file);
        }
        finally
        {
            Environment.Exit(0);
        }
    }

    private string Install(string folder)
    {
        _temp.Folder(folder);
        return _temp.File(folder + @"\Code.exe");
    }

    private string? Find() => new VsCode(
        (hive, key) => _registry.GetValueOrDefault((hive, key)),
        [Path.Combine(_temp.Path, "user"), Path.Combine(_temp.Path, "all")]).Find();

    [Fact]
    public void Every_place_is_searched_in_order()
    {
        Assert.Null(Find());

        // From the last place to the first one: each comes before those already there.
        var all = Install(@"all\Microsoft VS Code");
        Assert.Equal(all, Find());
        var user = Install(@"user\Microsoft VS Code");
        Assert.Equal(user, Find());
        var program = Install("a b");
        _registry[(RegistryHive.LocalMachine, Command)] = $"\"{program}\" \"%1\"";
        Assert.Equal(program, Find());
        program = Install("c");
        _registry[(RegistryHive.CurrentUser, Command)] = $"{program} %1";
        Assert.Equal(program, Find());
        program = Install("d");
        _registry[(RegistryHive.LocalMachine, AppPath)] = program;
        Assert.Equal(program, Find());
        program = Install("e");
        _registry[(RegistryHive.CurrentUser, AppPath)] = $"\"{program}\"";
        Assert.Equal(program, Find());

        // An entry that was left behind by an old installation.
        File.Delete(program);
        Assert.Equal(_registry[(RegistryHive.LocalMachine, AppPath)], Find());
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"")]
    [InlineData("Code.exe")]
    [InlineData("nonsense")]
    public void Unusable_entries_are_ignored(string value)
    {
        _registry[(RegistryHive.CurrentUser, AppPath)] = _registry[(RegistryHive.CurrentUser, Command)] = value;
        Assert.Null(Find());
    }

    [Fact]
    public void Real_search_finds_a_program_or_nothing()
    {
        if (new VsCode().Find() is { } program)
            Assert.True(File.Exists(program));
    }

    [Fact]
    public async Task Folder_reaches_the_program_unchanged_with_a_clean_environment()
    {
        var program = Path.ChangeExtension(typeof(VsCodeTests).Assembly.Location, ".exe");
        var file = Path.Combine(_temp.Path, "started");
        string[] own = [Out, "ELECTRON_RUN_AS_NODE", "VSCODE_IPC_HOOK_CLI", "vscode_other"];
        foreach (var name in own)
            Environment.SetEnvironmentVariable(name, name == Out ? file : "1");
        try
        {
            foreach (var folder in new[] { @"C:\", @"\\server\share", @"\\server\share\a b", @"C:\with some spaces\in it", @"C:\Grüße\日本語\x&y %PATH% ^'" })
            {
                Assert.Null(await new VsCode().Open(program, folder));
                var lines = await ReadWhenWritten(file);
                Assert.Equal([Path.GetDirectoryName(program)!, "", folder], lines);
                File.Delete(file);
            }
        }
        finally
        {
            foreach (var name in own)
                Environment.SetEnvironmentVariable(name, null);
        }
    }

    /// <summary>The program that writes the file may not have started yet, or may still be writing.</summary>
    private static async Task<string[]> ReadWhenWritten(string file)
    {
        for (var i = 0; ; i++)
        {
            try
            {
                return await File.ReadAllLinesAsync(file);
            }
            catch (IOException) when (i < 500)
            {
                await Task.Delay(20);
            }
        }
    }

    [Fact]
    public async Task Program_that_cannot_be_started_gives_the_reason()
    {
        Assert.NotEmpty((await new VsCode().Open(Path.Combine(_temp.Path, "missing.exe"), _temp.Path))!);
        Assert.NotEmpty((await new VsCode().Open(_temp.File("broken.exe", "not a program"), _temp.Path))!);
    }
}
