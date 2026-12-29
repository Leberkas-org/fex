# Proposal

## Why

Working on code in fex takes extra steps: opening the folder in VS Code needs the right-click menu or a terminal, and a new tab always starts at This PC instead of the folder the user is in. In the navigation pane, the user folder and Screenshots look like any other folder, and nothing sets apart the folders the user pinned.

## What Changes

- The command bar has a button that opens the current folder in VS Code. It is hidden if VS Code is not installed.
- A new tab opens the location of the active tab instead of This PC.
- The user folder and Screenshots get icons of their own in Quick access. Windows has none for them.
- Folders the user pinned show a pin at the right edge of their row in the navigation pane. The four default folders do not.

Out of scope for this change:

- Other editors, VS Code Insiders and VSCodium, and a setting to choose one.
- Opening selected files or folders in VS Code. The Windows menu already offers that if the user enabled it during installation.
- A keyboard shortcut for the VS Code button. It can be reached with Tab.
- Unpinning by clicking the pin. The menu stays the way to do that.
- Copying history, selection, filter or scroll position to a new tab.

## Capabilities

### New Capabilities

- `external-editor`: finding VS Code and opening the current folder in it.

### Modified Capabilities

- `tabs-and-windows`: a new tab opens the active tab's location.
- `explorer-appearance`: the user folder and Screenshots are an exception to showing the same icons as Windows.
- `location-navigation`: the navigation pane marks folders pinned by the user.

## Impact

- **Code:** command bar, navigation pane, file list and window commands in `Fex.App`; folder items and shell contracts in `Fex.Core`; known folders and finding VS Code in `Fex.Windows`.
- **Data:** none. Existing pins keep working.
- **Dependencies:** no new packages.
- **Overlap:** `add-git-integration` is being implemented and changes the same command bar, window and service files.
