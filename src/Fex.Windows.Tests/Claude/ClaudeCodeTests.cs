using System.Diagnostics;
using System.Text.Json;
using Fex.Core.Tests;
using Fex.Windows.Claude;

namespace Fex.Windows.Tests.Claude;

/// <summary>With a stand-in. No test starts Claude Code.</summary>
public sealed class ClaudeCodeTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly ClaudeCode _code;

    public ClaudeCodeTests() => _code = new(() => new Dictionary<string, string>
    {
        ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot")!, ["FEX_TEST_MARK"] = "here",
    });

    public void Dispose() => _temp.Dispose();

    private string Program(string text, string folder = "a b & c")
    {
        _temp.Folder(folder);
        return _temp.File($@"{folder}\claude.cmd", "@echo off\r\n" + text);
    }

    [Fact]
    public async Task List_gives_the_output_as_it_is()
    {
        var text = _temp.File("text", "[\"Grüße 日本\"]");
        Assert.Equal("[\"Grüße 日本\"]", await _code.List(Program($"type \"{text}\"\r\n"), default));
        Assert.Equal("agents --json --all here", (await _code.List(Program("echo %* %FEX_TEST_MARK%\r\n"), default))!.Trim());
        Assert.Null(await _code.List(Program("echo []\r\nexit /b 1\r\n"), default));
    }

    [Fact]
    public async Task Foreign_variables_are_not_handed_over()
    {
        Environment.SetEnvironmentVariable("FEX_TEST_FOREIGN", "foreign");
        try
        {
            Assert.DoesNotContain("foreign", await _code.List(Program("set\r\n"), default), StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable("FEX_TEST_FOREIGN", null);
        }
    }

    [Fact]
    public async Task Program_that_hangs_is_ended_with_its_children()
    {
        var file = Path.Combine(_temp.Path, "alive");
        var program = Program($"echo x> \"{file}\"\r\n%SystemRoot%\\System32\\ping.exe -n 60 127.0.0.1 >> \"{file}\"\r\n");
        using var limit = new CancellationTokenSource();
        var clock = Stopwatch.StartNew();
        var list = _code.List(program, limit.Token);
        Assert.True(SpinWait.SpinUntil(() => File.Exists(file), TimeSpan.FromSeconds(10)));
        limit.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => list);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20));

        // Nobody has it open any more.
        Assert.True(SpinWait.SpinUntil(() => CanDelete(file), TimeSpan.FromSeconds(10)));
    }

    private static bool CanDelete(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    [Fact]
    public async Task Stop_gives_the_reason_if_it_fails()
    {
        var log = Path.Combine(_temp.Path, "log");
        Assert.Null(await _code.Stop(Program($"echo %*> \"{log}\"\r\n"), "5a"));
        Assert.Equal("stop 5a", (await File.ReadAllTextAsync(log)).Trim());
        Assert.Equal("No session", await _code.Stop(Program("echo No session>&2\r\nexit /b 1\r\n"), "5a"));
        Assert.NotEmpty((await _code.Stop(Program("exit /b 1\r\n"), "5a"))!);
        Assert.NotEmpty((await _code.Stop(Path.Combine(_temp.Path, "gone.exe"), "5a"))!);
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("a b & c %PATH% ^ (x)")]
    public async Task Hook_writes_the_signal(string folder)
    {
        var appData = _temp.Folder(folder).Path;
        var settings = new SessionSettings(appData, "fex-copy");
        settings.Write();
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(settings.FilePath));
        Assert.Equal("none", json.RootElement.GetProperty("worktree").GetProperty("bgIsolation").GetString());
        var hook = json.RootElement.GetProperty("hooks").GetProperty("Stop")[0].GetProperty("hooks")[0];
        Assert.True(hook.GetProperty("async").GetBoolean());

        var start = new ProcessStartInfo(hook.GetProperty("command").GetString()!, hook.GetProperty("args").EnumerateArray().Select(a => a.GetString()!)) { CreateNoWindow = true };
        start.Environment["APPDATA"] = appData;
        using var process = Process.Start(start)!;
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
        Assert.True(File.Exists(settings.SignalPath));
    }

    [Fact]
    public void Settings_are_written_again_if_they_are_missing_or_changed()
    {
        var settings = new SessionSettings(_temp.Path, "fex");
        settings.Write();
        var text = File.ReadAllText(settings.FilePath);
        File.WriteAllText(settings.FilePath, "{}");
        settings.Write();
        Assert.Equal(text, File.ReadAllText(settings.FilePath));
        File.Delete(settings.FilePath);
        settings.Write();
        Assert.Equal(text, File.ReadAllText(settings.FilePath));
    }
}
