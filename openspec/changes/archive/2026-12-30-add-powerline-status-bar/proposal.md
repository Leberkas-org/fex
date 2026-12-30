# Proposal

## Why

The status bar is a line of plain text, while what matters in a repository is spread out: the branch is in the command bar, the changes are only visible with the preview pane open, and a running command moves the files down. A powerline, as many know it from their terminal, shows all of this in one place that is always visible.

## What Changes

- The status bar shows colored segments. On the left: number of items, selection. On the right: conflicts, unfinished operation, changes, ahead and behind, branch, free space.
- Segments can be clicked: the branch opens the branch menu, the changes open the Changes view, ahead and behind offers Fetch, Pull and Push.
- Running git commands and clones show their progress in a segment instead of a bar above the files.
- The branch moves from the command bar to the status bar. Fetch, Pull and Push stay where they are.
- A new section "Status bar" on the settings page has one switch for the whole feature, on by default, and options for style, place of the branch and each segment. Switched off, the status bar and the command bar are as before this change.
- The status bar stays visible while the settings page is open, so that changes can be seen at once.

See `mockup.html` for the look, the states and the options.

Out of scope for this change:

- Changing the order or the colors of the segments.
- Segments for other things, such as versions of tools, the time or output of scripts.
- Fetching in the background. Ahead and behind stay as of the last fetch.

## Capabilities

### New Capabilities

- `status-bar`: the segments of the status bar, what they show and do, and the options for them.

### Modified Capabilities

- `app-settings`: the status bar stays visible below the settings page.
- `file-list`: the selection in the status bar can be turned off.
- `git-repository`: the current branch is shown in the status bar, the command bar or both.

## Impact

- **Code:** a new slice `StatusBar` in `Fex.Core` and `Fex.App`; changes in `ExplorerWindow`, `FileCommandBar`, `ActivityBar`, `RepositoryModel`, `SettingsPage` and `AppSettings`.
- **Existing users:** after the update the branch is in another place. One switch brings the old look back.
- **Performance:** with the segment for changes, fex runs `git status` while a repository is open, even with the preview pane closed.
- **Dependencies:** none added.
- **Order:** needs `restructure-into-slices` to be finished, because that moves the same files, and `add-settings-page` to be archived first, because it creates the `app-settings` spec.
