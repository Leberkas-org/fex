using Fex.App.Tabs;
using Fex.App.Windows;
using Fex.Core.Git;
using Fex.Core.Navigation;
using Fex.Core.Programs;
using Fex.Core.Settings;

namespace Fex.App.Git;

/// <summary>The git commands of one window, with the questions they need.</summary>
public sealed class RepositoryCommands(
    GitFeature git, SettingsStore settings, IShellLauncher launcher, ExplorerWindow window, RepositoryModel model)
{
    private RepositoryState? State => model.State;

    /// <summary>Another command is running, or git refuses the repository.</summary>
    private bool IsReady => State is { Head: not null, Refusal: null, Running: null };

    public bool CanFetch => IsReady;

    public bool CanPull => IsReady && State!.Operation == GitOperation.None;

    public bool CanPush => IsReady && State!.Head is { Branch: not null, Commit: not null };

    public bool CanSwitch => CanPull;

    public bool CanAbort => IsReady && State!.Operation is not (GitOperation.None or GitOperation.Patches);

    public Task Fetch() => CanFetch ? Run(new GitCommand.Fetch()) : Task.CompletedTask;

    public Task Pull() => CanPull ? Run(new GitCommand.Pull()) : Task.CompletedTask;

    public Task Push() => CanPush ? Run(new GitCommand.Push()) : Task.CompletedTask;

    public Task Switch(string reference) => CanSwitch ? Run(new GitCommand.Switch(reference)) : Task.CompletedTask;

    public async Task CreateBranch()
    {
        if (CanSwitch && await window.AskForText("New branch", "Name of the new branch. It starts at the current commit.", "Create") is { } name)
            await Run(new GitCommand.CreateBranch(name));
    }

    public async Task Abort()
    {
        if (!CanAbort)
            return;
        var name = OperationName(State!, model.Draft);
        if (await window.Ask(
            $"Abort {name}", $"Do you want to abort the {name}? The files return to their state before it, and conflicts you have already resolved are lost.",
            $"Abort {name}", "Go back"))
            await Run(new GitCommand.Abort());
    }

    public async Task OpenWebsite(Uri address)
    {
        var tab = window.Tabs.Active;
        if (await launcher.OpenWebsite(address) is { } error)
            tab?.ShowError(error);
    }

    internal static string OperationName(RepositoryState state, RepositoryDraft draft) => draft.IsFromPull ? "pull" : state.Operation switch
    {
        GitOperation.Rebase => "rebase",
        GitOperation.CherryPick => "cherry-pick",
        GitOperation.Revert => "revert",
        GitOperation.Patches => "patches",
        _ => "merge",
    };

    public async Task<bool> Commit(IReadOnlyList<GitChange> files, string message)
    {
        if (model.Current is not { } repository || !await Run(new GitCommand.Commit(files, message)))
            return false;
        repository.Draft.Message = "";
        return true;
    }

    /// <summary>Asks what has to be asked, and shows why a command failed. True if it was done.</summary>
    private async Task<bool> Run(GitCommand command)
    {
        if (model.Current is not { } repository || window.Tabs.Active is not { } tab)
            return false;
        var answer = HookAnswer.None;
        while (true)
        {
            switch (await git.Work.Track(() => repository.Session.Run(command, answer)))
            {
                case GitResult.Done:
                    return true;

                case GitResult.Failed failed:
                    tab.ShowError(failed.Message);
                    return false;

                case GitResult.Busy:
                    tab.ShowError("Another command is still running in this repository.");
                    return false;

                case GitResult.Stopped:
                    repository.Draft.IsFromPull = true;
                    if (model.Current?.Root == repository.Root)
                        model.SetView(RepositoryView.Changes);
                    return false;

                case GitResult.AskAboutHooks question:
                    switch (await AskAboutHooks(command, question.Hooks))
                    {
                        case 0:
                            answer = HookAnswer.Skip;
                            break;
                        case 1:
                            settings.ApproveHooks(repository.Root, true);
                            answer = HookAnswer.Run;
                            break;
                        default:
                            return false;
                    }

                    break;

                case GitResult.AskForRemote question:
                    var choice = await window.AskForChoice(
                        "Push to which remote?", ["This branch is not on a server yet, and the repository has several remotes."],
                        [.. question.Remotes, "Cancel"]);
                    if (choice < 0 || choice >= question.Remotes.Count)
                        return false;
                    command = new GitCommand.Push(question.Remotes[choice]);
                    break;

                default:
                    return false;
            }
        }
    }

    private Task<int> AskAboutHooks(GitCommand command, RepositoryHooks hooks)
    {
        var name = command switch
        {
            GitCommand.Fetch => "Fetch",
            GitCommand.Pull => "Pull",
            GitCommand.Push => "Push",
            GitCommand.Switch => "Switch branch",
            GitCommand.CreateBranch => "Create the branch",
            GitCommand.Commit => "Commit",
            _ => "Abort",
        };
        var names = hooks.Names.Count == 1 ? hooks.Names[0] : string.Join(", ", hooks.Names.SkipLast(1)) + " and " + hooks.Names[^1];
        return window.AskForChoice(
            $"{name} without this repository's hooks?",
            [
                $"This would normally run {names}. {(hooks.Names.Count == 1 ? "It is a program" : "They are programs")} stored in "
                + $"{hooks.Folder}, so fex does not run {(hooks.Names.Count == 1 ? "it" : "them")} unless you approve.",
                "If you approve, hooks run with every git command you use here, also after a pull has changed them. "
                + "You can turn this off in the branch menu.",
            ],
            ["Continue without hooks", "Always run hooks in this repository", "Cancel"]);
    }

    // Pasted addresses

    /// <summary>Clones a repository into the open folder, or offers it as the origin of the open repository.</summary>
    public async Task Use(GitAddress address)
    {
        if (window.Tabs.Active is not { } tab)
            return;
        if (tab.Location is not FolderLocation folder)
        {
            tab.ShowError("Open the folder that should contain the repository first, then paste the address again.");
            return;
        }

        string? root;
        try
        {
            root = await git.Repositories.FindRoot(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or TimeoutException)
        {
            tab.ShowError(e.Message);
            return;
        }

        if (root is null)
            await Clone(tab, folder, address);
        else if (window.Tabs.Active == tab && tab.Location.Equals(folder))
            await SetOrigin(tab, address);
    }

    private async Task Clone(TabViewModel tab, FolderLocation folder, GitAddress address)
    {
        switch (await git.Clones.Run(address, folder))
        {
            case GitResult.Done when tab.Location.Equals(folder):
                tab.Navigate(folder.Child(address.Name));
                break;
            case GitResult.Failed failed:
                tab.ShowError($"'{address.Name}' could not be cloned.\n{failed.Message}");
                break;
        }
    }

    private async Task SetOrigin(TabViewModel tab, GitAddress address)
    {
        if (model.State is null)
            model.Refresh();
        var state = await model.Known();
        if (state?.Head is null)
        {
            tab.ShowError(state?.Refusal ?? "The address cannot be added as origin, because git is not available.");
            return;
        }

        if (state.Origin == address.DisplayText)
        {
            tab.ShowError($"{address.DisplayText} already is the origin of this repository.");
            return;
        }

        var name = Path.GetFileName(state.Root);
        var agreed = state.Origin is { } current
            ? await window.Ask(
                "Replace origin", $"The origin of '{name}' is\n{current}\n\nDo you want to replace it with\n{address.DisplayText}?", "Replace", "Cancel")
            : await window.Ask("Add origin", $"Do you want to add this address as the origin of '{name}'?\n{address.DisplayText}", "Add", "Cancel");
        if (agreed)
            await Run(new GitCommand.SetOrigin(address));
    }
}
