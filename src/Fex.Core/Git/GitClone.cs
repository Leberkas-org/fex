namespace Fex.Core.Git;

/// <summary>Creates a copy of a repository from a server.</summary>
internal static class GitClone
{
    /// <param name="target">The folder to create. It must not exist yet.</param>
    public static async Task<GitResult> Run(
        GitRunner runner, string address, string target, Action<string> report, CancellationToken cancellation)
    {
        if (Path.Exists(target))
            return new GitResult.Failed($"There is already a folder or file named '{Path.GetFileName(target)}' here.");
        try
        {
            var git = await runner.OpenForClone(target, cancellation);
            var output = await git.Command(
                ["clone", "--progress", "--no-recurse-submodules", "--end-of-options", address, target], HookUse.OfUser, cancellation,
                new GitCall(Progress: line =>
                {
                    if (line.Contains('%'))
                        report(line.StartsWith("remote: ", StringComparison.Ordinal) ? line[8..].Trim() : line.Trim());
                }));
            return output.IsOk ? new GitResult.Done() : new GitResult.Failed(GitMessages.Clean(output.Error));
        }
        catch (Exception e) when (e is GitException or GitMissingException)
        {
            return new GitResult.Failed(e.Message);
        }
        catch (OperationCanceledException)
        {
            // Git was ended and could not clean up after itself. The folder did not exist before.
            await Task.Run(() => Delete(target), CancellationToken.None);
            return new GitResult.Cancelled();
        }
    }

    private static void Delete(string folder)
    {
        for (var attempt = 0; attempt < 20 && Directory.Exists(folder); attempt++)
        {
            try
            {
                foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions
                         { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                    file.Attributes = FileAttributes.Normal;
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }
}
