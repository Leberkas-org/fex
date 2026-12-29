# Proposal

## Why

Working in a repository means switching between the file explorer and a terminal or git client for everyday steps. fex already shows the folder, and its preview pane is empty whenever no file is selected, so it can show the history and offer the common commands there.

## What Changes

- Folders inside a git repository are recognized, and the command bar shows the current branch with its ahead and behind counts.
- The preview pane shows the repository while no file is selected, with two views: **History** with the commit graph, and **Changes** with the changed files.
- The graph shows a picture per commit author: their initials, or their Gravatar profile picture once the user turns that on.
- Commands to fetch, pull, push, switch branch, create a branch and commit ticked files.
- Pasting the address of a repository clones it into the open folder, or offers to add it as `origin` inside a repository.
- Git is started only from PATH, never from the opened folder, and a repository cannot choose which programs run.
- Hooks do not run unless the user approves them for that repository. fex asks before a command would skip them.

Out of scope for this change:

- Staging parts of files, amending, stashing, and showing diffs.
- Discard, reset, force push, deleting branches, rebase and cherry-pick.
- Resolving conflicts. fex lists the files and can abort the pull.
- Fetching automatically.
- Status marks in the file list.
- Creating repositories, and managing submodules and worktrees. Opening them works.
- Undoing git commands with Ctrl+Z.

## Capabilities

### New Capabilities

- `git-repository`: recognizing a repository, showing its branch, keeping it current, and which programs and hooks may run.
- `git-history`: the commit graph in the preview pane, author pictures and the details of a commit.
- `git-commands`: fetch, pull, push, branches, the list of changes and committing.

### Modified Capabilities

- `file-preview`: inside a repository, the pane shows the repository instead of a neutral message while there is not exactly one selected file.

## Impact

- **Code:** new git service in `Fex.Core`, new pane and branch button in `Fex.App`, and new settings for approved repositories and profile pictures.
- **Dependencies:** no new packages. Needs git installed; without it the git features are hidden and the rest of fex is unchanged.
- **System:** starts `git.exe`, which may start programs from the user's own git config, such as a credential manager.
- **Network:** the first web requests made by fex itself. Only if turned on, hashes of commit authors' email addresses are sent to gravatar.com.
- **Data:** commands change repositories and remotes. Commits, pushes and pulls cannot be undone in fex.
- **Order:** builds on the preview pane and command bar of `add-file-explorer-v1`.
- **Mockup:** `mockup.html` in this change.
