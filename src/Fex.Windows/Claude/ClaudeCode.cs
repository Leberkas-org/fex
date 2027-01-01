using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Fex.Core.Claude;
using Fex.Windows.Programs;

namespace Fex.Windows.Claude;

/// <summary>Runs the commands of Claude Code without a window.</summary>
/// <param name="readEnvironment">The variables for the program. Those of this app could come from another session.</param>
public sealed class ClaudeCode(Func<IReadOnlyDictionary<string, string>> readEnvironment) : IClaudeCode
{
    private static readonly TimeSpan StopLimit = TimeSpan.FromSeconds(30);

    public ClaudeCode()
        : this(UserEnvironment.Read)
    {
    }

    public async Task<string?> List(string program, CancellationToken cancel)
    {
        var (exitCode, output, _) = await Run(program, cancel, "agents", "--json", "--all");
        return exitCode == 0 ? output : null;
    }

    public Task<string?> Stop(string program, string id) => Task.Run(async () =>
    {
        try
        {
            using var limit = new CancellationTokenSource(StopLimit);
            var (exitCode, output, error) = await Run(program, limit.Token, "stop", id);
            if (exitCode == 0)
                return null;
            var message = string.IsNullOrWhiteSpace(error) ? output : error;
            return string.IsNullOrWhiteSpace(message) ? "Claude Code gave no reason." : message.Trim();
        }
        catch (OperationCanceledException)
        {
            return "Claude Code does not answer.";
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            return e.Message;
        }
    });

    private async Task<(int ExitCode, string Output, string Error)> Run(string program, CancellationToken cancel, params string[] arguments)
    {
        var start = new ProcessStartInfo(program, arguments)
        {
            CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Environment.SystemDirectory,
        };
        start.Environment.Clear();
        foreach (var (name, value) in readEnvironment())
            start.Environment[name] = value;
        using var process = Process.Start(start)!;
        try
        {
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync(cancel);
            var error = process.StandardError.ReadToEndAsync(cancel);
            await process.WaitForExitAsync(cancel);
            return (process.ExitCode, await output, await error);
        }
        catch (OperationCanceledException)
        {
            End(process);
            throw;
        }
    }

    private static void End(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or AggregateException)
        {
            // It has just ended by itself.
        }
    }
}
