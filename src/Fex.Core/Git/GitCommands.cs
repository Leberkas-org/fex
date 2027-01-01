using System.Text;

namespace Fex.Core.Git;

/// <summary>Learns how far a command is.</summary>
internal interface ICommandMonitor
{
    /// <param name="text">A line of git, such as "Receiving objects: 45%".</param>
    void Report(string text);

    /// <summary>From now on the command changes the repository and has to come to its end.</summary>
    void BeginChanges();
}

/// <summary>Runs one command of the user from its checks to its result.</summary>
internal sealed class GitCommands(
    GitRunner runner, GitFolders folders, HookAnswer answer, bool isApproved, ICommandMonitor monitor, CancellationToken cancellation)
{
    private readonly HookUse _hooks = isApproved || answer == HookAnswer.Run ? HookUse.All : HookUse.OfUser;

    /// <summary>Thrown to leave a command from any depth.</summary>
    private sealed class ResultException(GitResult result) : Exception
    {
        public GitResult Result => result;
    }

    public async Task<GitResult> Run(GitCommand command)
    {
        try
        {
            var git = await runner.Open(folders.Root, cancellation);
            if (git.Settings.RefuseAll() is { } reason)
                return new GitResult.Failed(reason);
            var head = await GitReader.ReadHead(git, cancellation);
            var operation = folders.FindOperation();
            if (operation != GitOperation.None
                && command is GitCommand.Pull or GitCommand.Switch or GitCommand.CreateBranch or GitCommand.CreateTag or GitCommand.Commit)
                return new GitResult.Failed("Another operation in this repository is unfinished. Finish or abort it first.");

            await (command switch
            {
                GitCommand.Fetch => Fetch(git, command, DefaultRemote(git, head)),
                GitCommand.Pull => Pull(git, command, head),
                GitCommand.Push push => Push(git, push, head),
                GitCommand.Switch change => Switch(git, change, head),
                GitCommand.CreateBranch create => Create(git, create),
                GitCommand.CreateTag tag => CreateTag(git, tag),
                GitCommand.Commit commit => Commit(git, commit),
                GitCommand.Abort => Abort(git, command, operation),
                GitCommand.SetOrigin origin => SetOrigin(git, origin),
                _ => throw new ArgumentOutOfRangeException(nameof(command)),
            });
            return new GitResult.Done();
        }
        catch (ResultException e)
        {
            return e.Result;
        }
        catch (GitException e)
        {
            return new GitResult.Failed(e.Message);
        }
        catch (GitMissingException e)
        {
            return new GitResult.Failed(e.Message);
        }
        catch (OperationCanceledException)
        {
            return new GitResult.Cancelled();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new GitResult.Failed(e.Message);
        }
    }

    private static ResultException Fail(string message) => new(new GitResult.Failed(message));

    private async Task Do(GitContext git, IReadOnlyList<string> arguments, GitCall? call = null)
    {
        call = (call ?? new GitCall()) with { Progress = Report };
        var output = await git.Command(arguments, _hooks, cancellation, call);
        if (output.IsOk)
            return;
        cancellation.ThrowIfCancellationRequested();

        // Some messages, for example that there is nothing to commit, are written as normal output.
        var text = GitMessages.Clean(output.Error);
        throw Fail(text.Length > 0 ? text : GitMessages.Clean(output.Text) is { Length: > 0 } other ? other : $"git ended with code {output.ExitCode}.");
    }

    private void Report(string line)
    {
        if (line.Contains('%'))
            monitor.Report(GitMessages.WithoutPasswords(line.StartsWith("remote: ", StringComparison.Ordinal) ? line[8..] : line).Trim());
    }

    // Hooks

    private void AskAboutHooks(GitContext git, GitCommand command, RepositoryHooks? more = null)
    {
        if (isApproved || answer != HookAnswer.None)
            return;
        var own = GitHooks.Find(git, folders.CommonFolder, GitHooks.TriggeredBy(command));
        if (own is null && more is null)
            return;
        throw new ResultException(new GitResult.AskAboutHooks(
            new RepositoryHooks([.. (own?.Names ?? []).Union(more?.Names ?? [])], (own ?? more)!.Folder)));
    }

    // Remotes

    internal static IReadOnlyList<string> Remotes(GitContext git) =>
        [.. git.Settings.All.Where(s => s is { Section: "remote", Name: "url", Subsection.Length: > 0 }).Select(s => s.Subsection!).Distinct()];

    private static string DefaultRemote(GitContext git, GitHead head)
    {
        var remotes = Remotes(git);
        if (head.UpstreamRemote is { } remote && remotes.Contains(remote))
            return remote;
        return remotes switch
        {
            [] => throw Fail("This repository has no remote. Copy the address of one and paste it here to add it."),
            [var only] => only,
            _ => remotes.Contains("origin") ? "origin" : remotes[0],
        };
    }

    private async Task<IReadOnlyList<string>> Addresses(GitContext git, string remote, bool push)
    {
        IReadOnlyList<string> arguments = push ? ["remote", "get-url", "--push", "--all"] : ["remote", "get-url", "--all"];
        var output = await GitReader.Ask(git, [.. arguments, "--end-of-options", remote], cancellation);
        var addresses = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return git.Settings.Refuse(remote, addresses) is { } reason ? throw Fail(reason) : addresses;
    }

    /// <summary>A path on this computer or in the network. Git then runs both sides here.</summary>
    internal static bool IsLocal(string address)
    {
        if (address.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            return true;
        if (address.Contains("://", StringComparison.Ordinal) || address.Contains("::", StringComparison.Ordinal))
            return false;
        var colon = address.IndexOf(':');
        var slash = address.IndexOfAny(['/', '\\']);
        return colon < 0 || colon == 1 || slash >= 0 && slash < colon;
    }

    private async Task Fetch(GitContext git, GitCommand command, string remote)
    {
        await Addresses(git, remote, push: false);
        AskAboutHooks(git, command);
        await Do(git, ["fetch", "--progress", "--no-recurse-submodules", .. FetchArguments(git, remote)]);
    }

    /// <summary>Settings can say that fetching replaces local branches. fex keeps to the usual place for remote ones.</summary>
    private static IReadOnlyList<string> FetchArguments(GitContext git, string remote)
    {
        var changesLocal = git.Settings.All
            .Where(s => s.Section == "remote" && s.Subsection == remote && s.Name == "fetch" && s.Value is not null)
            .Select(s => s.Value!.Split(':'))
            .Any(p => p.Length > 1 && !p[1].StartsWith("refs/remotes/", StringComparison.Ordinal) && !p[1].StartsWith("refs/tags/", StringComparison.Ordinal));
        return changesLocal
            ? ["--refmap=", "--end-of-options", remote, $"+refs/heads/*:refs/remotes/{remote}/*"]
            : ["--end-of-options", remote];
    }

    private async Task Pull(GitContext git, GitCommand command, GitHead head)
    {
        if (head is not { Branch: { } branch, Upstream: { } upstream })
            throw Fail("The current branch does not follow a branch on a server. Push it first.");
        AskAboutHooks(git, command);
        if (head.UpstreamRemote is { } remote and not ".")
        {
            await Addresses(git, remote, push: false);
            await Do(git, ["fetch", "--progress", "--no-recurse-submodules", .. FetchArguments(git, remote)]);

            // The settings may have changed in the meantime.
            git = await runner.Open(folders.Root, cancellation);
        }

        if (!(await git.Read(["rev-parse", "--verify", "-q", upstream + "^{commit}"], cancellation)).IsOk)
            throw Fail($"The branch that '{branch}' follows no longer exists on the server.");
        await CheckFilters(git, upstream);
        monitor.BeginChanges();

        // Does what a complete pull would do, but without the server, so that it cannot hang in the middle.
        var output = await git.Command(
            ["pull", "--no-recurse-submodules", "--no-stat", "--no-edit", "--", ".", upstream], _hooks, CancellationToken.None);
        if (output.IsOk)
            return;
        if (folders.FindOperation() != GitOperation.None)
            throw new ResultException(new GitResult.Stopped());
        throw Fail(GitMessages.Clean(output.Error));
    }

    private async Task Push(GitContext git, GitCommand.Push command, GitHead head)
    {
        if (head is not { Branch: { } branch, Commit: not null })
            throw Fail("There is no branch with commits to push.");
        var remotes = Remotes(git);
        var hasUpstream = head is { UpstreamRemote: { } followed, UpstreamBranch.Length: > 0 } && remotes.Contains(followed);
        var remote = hasUpstream ? head.UpstreamRemote! : command.Remote ?? remotes switch
        {
            [] => DefaultRemote(git, head),
            [var only] => only,
            _ => throw new ResultException(new GitResult.AskForRemote(remotes)),
        };
        var (isLocal, hooks) = await CheckReceiver(git, remote);
        AskAboutHooks(git, command, hooks);
        var target = hasUpstream ? head.UpstreamBranch! : $"refs/heads/{branch}";
        var output = await Send(git, remote, isLocal, hasUpstream ? [] : ["--set-upstream"], $"refs/heads/{branch}:{target}");
        if (output.IsOk)
            return;
        cancellation.ThrowIfCancellationRequested();
        var message = GitMessages.Clean(output.Error);
        if (output.Text.Contains("[rejected] (non-fast-forward)", StringComparison.Ordinal)
            || output.Text.Contains("[rejected] (fetch first)", StringComparison.Ordinal))
            message = "The branch on the server has commits that are missing here. Pull first, then push again.\n" + message;
        throw Fail(message);
    }

    /// <summary>Whether git runs the receiving side here, and the hooks it would then run there.</summary>
    private async Task<(bool IsLocal, RepositoryHooks? Hooks)> CheckReceiver(GitContext git, string remote)
    {
        var addresses = await Addresses(git, remote, push: true);
        var isLocal = addresses.All(IsLocal);
        if (!isLocal && addresses.Any(IsLocal))
            throw Fail($"The remote '{remote}' has addresses on this computer and on a server. fex cannot push to both at once.");
        return (isLocal, isLocal ? await HooksOfReceivers(addresses) : null);
    }

    /// <summary>Pushes one branch or tag, and never overwrites what the server has.</summary>
    private Task<GitOutput> Send(GitContext git, string remote, bool isLocal, IReadOnlyList<string> options, string references) =>
        git.Command(
        [
            "push", "--progress", "--porcelain", "--no-force", "--no-recurse-submodules", .. isLocal ? [ReceivePack()] : (IEnumerable<string>)[],
            .. options, "--end-of-options", remote, references,
        ], _hooks, cancellation, new GitCall(Progress: Report));

    /// <summary>
    /// Git also runs the receiving side for a repository on this computer, with that one's settings. It needs the same rules.
    /// </summary>
    private string ReceivePack()
    {
        var command = "git -c core.fsmonitor=false -c core.alternateRefsCommand=': '";
        if (_hooks != HookUse.All)
            command += $" -c core.hooksPath='{runner.NoHooks.Replace('\\', '/').Replace("'", "'\\''")}'";
        return $"--receive-pack={command} receive-pack";
    }

    private async Task<RepositoryHooks?> HooksOfReceivers(IEnumerable<string> addresses)
    {
        foreach (var address in addresses)
        {
            var path = address.StartsWith("file://", StringComparison.OrdinalIgnoreCase) ? new Uri(address).LocalPath : address;
            path = Path.GetFullPath(path, folders.Root);
            if (!Directory.Exists(path))
                continue;
            var common = Directory.Exists(Path.Combine(path, ".git")) ? Path.Combine(path, ".git") : path;
            if (GitHooks.Find(await runner.Open(path, cancellation), common, GitHooks.OfReceiver) is { } hooks)
                return hooks;
        }

        return null;
    }

    // Branches

    private async Task Switch(GitContext git, GitCommand.Switch command, GitHead head)
    {
        const string local = "refs/heads/", remote = "refs/remotes/";
        AskAboutHooks(git, command);
        await CheckFilters(git, command.Reference);
        string[] arguments;
        if (command.Reference.StartsWith(local, StringComparison.Ordinal))
        {
            arguments = ["--no-guess", "--end-of-options", command.Reference[local.Length..]];
        }
        else
        {
            var name = command.Reference[remote.Length..];
            var owner = Remotes(git).Where(r => name.StartsWith(r + "/", StringComparison.Ordinal)).MaxBy(r => r.Length)
                ?? throw Fail($"The remote of '{name}' no longer exists.");
            var branch = name[(owner.Length + 1)..];
            var exists = (await git.Read(["show-ref", "--verify", "-q", local + branch], cancellation)).IsOk;
            arguments = exists
                ? ["--no-guess", "--end-of-options", branch]
                : ["--create", branch, "--track", "--end-of-options", command.Reference];
        }

        monitor.BeginChanges();
        await Do(git, ["switch", "--quiet", "--no-recurse-submodules", .. arguments]);
    }

    private async Task Create(GitContext git, GitCommand.CreateBranch command)
    {
        // Git understands some names, such as "@{-1}", as another branch.
        var name = command.Name.Trim();
        var check = await git.Read(["check-ref-format", "--branch", name], cancellation);
        if (!check.IsOk || check.Text.Trim() != name)
            throw Fail($"'{name}' cannot be the name of a branch. Spaces and some special characters are not allowed.");
        var references = await GitReader.ReadReferences(git, cancellation);

        // Windows does not distinguish names that differ only in case.
        if (references.FirstOrDefault(r => r.Kind == GitReferenceKind.Branch && r.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } same)
            throw Fail($"There is already a branch named '{same.Name}'.");
        AskAboutHooks(git, command);
        monitor.BeginChanges();
        await Do(git, ["switch", "--quiet", "--no-recurse-submodules", "--create", name]);
    }

    // Tags

    private async Task CreateTag(GitContext git, GitCommand.CreateTag command)
    {
        var name = command.Name.Trim();
        var reference = $"refs/tags/{name}";
        if (name.StartsWith('-') || !(await git.Read(["check-ref-format", reference], cancellation)).IsOk)
            throw Fail($"'{name}' cannot be the name of a tag. Spaces and some special characters are not allowed.");
        var exists = await CheckExisting(git, command, name);

        var receiver = default((bool IsLocal, RepositoryHooks? Hooks));
        if (command.Remote is { } remote)
        {
            if (!Remotes(git).Contains(remote))
                throw Fail($"The remote '{remote}' no longer exists.");
            receiver = await CheckReceiver(git, remote);
            if (command.Unpushed != UnpushedCommit.Push && !await IsOnServer(git, command.Target, remote))
            {
                throw command.Unpushed == UnpushedCommit.Ask
                    ? new ResultException(new GitResult.AskAboutUnpushed())
                    : Fail($"The commit {GitHead.ShortId(command.Target)} is not on '{remote}' yet. Push the branch first, then try again.");
            }
        }

        AskAboutHooks(git, command, receiver.Hooks);
        cancellation.ThrowIfCancellationRequested();
        if (!exists)
        {
            // Settings can ask for a signature, which would need a message. This takes only a moment, so it is not cancelled halfway.
            var output = await git.Command(
                ["tag", "--no-sign", "--end-of-options", name, command.Target], _hooks, CancellationToken.None);
            if (!output.IsOk)
                throw Fail(GitMessages.Clean(output.Error));
        }

        if (command.Remote is not null)
            await PushTag(git, command.Remote, receiver.IsLocal, name, exists ? null : command.Target);
    }

    /// <summary>Whether the very same tag is here already, which then only has to be pushed.</summary>
    private async Task<bool> CheckExisting(GitContext git, GitCommand.CreateTag command, string name)
    {
        // Also those that do not lead to a commit, which the app does not show.
        const string start = "refs/tags/";
        var names = (await GitReader.Ask(git, ["for-each-ref", "--format=%(refname)", start], cancellation))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(n => n[start.Length..]).ToList();

        // Windows does not distinguish names that differ only in case.
        if ((names.Find(n => n == name) ?? names.Find(n => n.Equals(name, StringComparison.OrdinalIgnoreCase))) is not { } same)
            return false;
        if (same == name && command.Remote is not null)
        {
            var target = await git.Read(["rev-parse", "--verify", "-q", $"{start}{name}^{{commit}}"], cancellation);
            if (target.IsOk && target.Text.Trim() == command.Target)
                return true;
        }

        throw Fail($"There is already a tag named '{same}'.");
    }

    /// <summary>As far as the last contact with the server has shown.</summary>
    private async Task<bool> IsOnServer(GitContext git, string commit, string remote) =>
        (await GitReader.Ask(
            git, ["for-each-ref", "--count=1", "--format=%(refname)", $"--contains={commit}", $"refs/remotes/{remote}/"], cancellation)).Length > 0;

    /// <param name="created">The commit, if the tag was created just now.</param>
    private async Task PushTag(GitContext git, string remote, bool isLocal, string name, string? created)
    {
        var reference = $"refs/tags/{name}";
        GitOutput output;
        try
        {
            output = await Send(git, remote, isLocal, ["--no-follow-tags"], $"{reference}:{reference}");
        }
        catch (OperationCanceledException)
        {
            throw Fail($"The push was cancelled. {HowToRepeat(name)}");
        }

        if (output.IsOk)
        {
            if (output.Text.Split('\n').Any(l => l.StartsWith("=\t", StringComparison.Ordinal)))
                throw Fail($"The tag '{name}' is already on '{remote}'.");
            return;
        }

        if (!output.Text.Contains("[rejected] (already exists)", StringComparison.Ordinal))
            throw Fail($"The tag '{name}' was not pushed. {HowToRepeat(name)}\n{GitMessages.Clean(output.Error)}");

        // The own tag would only get in the way of the one on the server. Git deletes it only if it is still the same.
        var isGone = created is not null
            && (await git.Command(["update-ref", "-d", reference, created], _hooks, CancellationToken.None)).IsOk;
        throw Fail($"There is already another tag named '{name}' on '{remote}', which was not changed. "
            + (isGone ? "Fetch to see it here." : "Yours is still here."));
    }

    private static string HowToRepeat(string name) =>
        $"It is still here. To push it, create '{name}' again at the same commit.";

    private async Task Abort(GitContext git, GitCommand command, GitOperation operation)
    {
        var name = operation switch
        {
            GitOperation.Merge => "merge",
            GitOperation.Rebase => "rebase",
            GitOperation.CherryPick => "cherry-pick",
            GitOperation.Revert => "revert",
            _ => throw Fail("There is nothing to abort."),
        };
        AskAboutHooks(git, command);
        monitor.BeginChanges();
        await Do(git, [name, "--abort"]);
    }

    private async Task SetOrigin(GitContext git, GitCommand.SetOrigin command)
    {
        monitor.BeginChanges();
        await Do(git, ["remote", Remotes(git).Contains("origin") ? "set-url" : "add", "--end-of-options", "origin", command.Address.Text]);
    }

    /// <summary>Refuses to write files whose content would be wrong without a program that only the repository names.</summary>
    private async Task CheckFilters(GitContext git, string target)
    {
        if (git.Settings.MissingFilters is not { Count: > 0 } filters)
            return;
        var names = await GitReader.Ask(git, ["ls-tree", "-r", "-z", "--name-only", "--full-tree", target], cancellation);
        Refuse(filters, await GitReader.FindFiltered(git, names.Split('\0', StringSplitOptions.RemoveEmptyEntries), filters, cancellation));
    }

    private static void Refuse(IReadOnlyList<string> filters, IReadOnlyList<string> files)
    {
        if (files.Count > 0)
            throw Fail($"{GitSettings.Reason($"filter.{filters[0]}")}\n'{files[0]}' uses it. Nothing was changed.");
    }

    // Commit

    private async Task Commit(GitContext git, GitCommand.Commit command)
    {
        if (command.Files.Count == 0 || string.IsNullOrWhiteSpace(command.Message))
            throw Fail("Choose at least one file and enter a message.");
        if (git.Settings.MissingFilters is { Count: > 0 } filters)
        {
            var files = command.Files.Where(f => f.Kind != GitChangeKind.Deleted).Select(f => f.Path);
            Refuse(filters, await GitReader.FindFiltered(git, files, filters, cancellation));
        }

        AskAboutHooks(git, command);
        monitor.BeginChanges();
        var isNew = ToInput(command.Files.Where(f => f.IsUntracked).Select(f => f.Path));
        var message = Path.Combine(runner.Folder, $"message-{Guid.NewGuid():N}.txt");
        try
        {
            await File.WriteAllTextAsync(message, command.Message.ReplaceLineEndings("\n"), new UTF8Encoding(false), CancellationToken.None);

            // Git commits only files it knows. This makes it know them without their content.
            if (isNew.Length > 0)
                await Do(git, ["add", "--intent-to-add", .. FromInput], new GitCall(isNew));
            try
            {
                await Do(
                    git,
                    ["commit", "--quiet", "--only", "--cleanup=whitespace", $"--file={message}", .. FromInput],
                    new GitCall(
                        ToInput(command.Files.SelectMany(f => f.OldPath is { } old ? new[] { f.Path, old } : [f.Path])),
                        Settings: [("i18n.commitEncoding", "UTF-8")]));
            }
            catch (ResultException) when (isNew.Length > 0)
            {
                await git.Command(["rm", "--cached", "--quiet", "--force", .. FromInput], _hooks, CancellationToken.None, new GitCall(isNew));
                throw;
            }
        }
        finally
        {
            File.Delete(message);
        }
    }

    private static string[] FromInput => ["--pathspec-from-file=-", "--pathspec-file-nul"];

    private static string ToInput(IEnumerable<string> paths) => string.Concat(paths.Select(p => p + "\0"));
}
