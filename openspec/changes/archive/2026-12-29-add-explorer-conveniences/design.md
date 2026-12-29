# Design

## Context

See `proposal.md` for motivation and `specs/` for behavior. Facts that shape the approach, checked on 2026-12-29:

- The new tab button and Ctrl+T both run `AppCommand.NewTab`, which opens `Location.ThisPc`.
- Requested by path the way `ShellImages` does it, Windows returns the plain folder icon for the profile folder and Screenshots. Their entries under `FolderDescriptions` have no icon either, unlike Downloads and Pictures.
- Pins are stored as paths. Nothing records which of them came from the defaults.
- The navigation pane creates its icons from `FolderItem.ForFolder`; the Quick access page gets its items from `LocationReader.ReadPins`. `ItemIcon` draws in the first, `FileListView` in the second.
- `ShellServices` holds the Windows features that tests replace, so that no test starts a program.
- VS Code is installed for all users on the development machine. It is registered under `App Paths\Code.exe` and `Classes\Applications\Code.exe` in `HKLM`. A per-user installation has not been examined.

## Goals / Non-Goals

**Goals:**

- No registry or disk access on the UI thread.
- No test ever starts VS Code.

**Non-Goals:**

- A general interface for external tools. One program does not justify it.
- Extracting or shipping icons of Windows or VS Code.

## Decisions

### 1. Find VS Code through its registration

`Fex.Windows` looks for `Code.exe` in this order and takes the first file that exists:

1. `App Paths\Code.exe`, in `HKCU`, then `HKLM`
2. The program in `Classes\Applications\Code.exe\shell\open\command`, in the same order
3. `%LOCALAPPDATA%\Programs\Microsoft VS Code` and `%ProgramFiles%\Microsoft VS Code`

Searching PATH was rejected: adding VS Code to it is optional, and it leads to `code.cmd`, which needs a command prompt and its quoting rules. The `vscode://file/` address was rejected because it can ask for confirmation and gives no error.

The search runs in the background after the first window is shown and again when a window is activated. `AppServices` holds the result, so that all windows show the same. A search that is still running is not started twice.

### 2. Start the program directly

A new interface in `ShellContracts.cs`, next to `IShellLauncher`, has two members: find VS Code, and open a folder in it, returning an error message or null like `IShellLauncher.Open`. `ShellServices` carries it and `TestShell` records the calls.

- `Code.exe` is started by absolute path without a shell. The folder is passed through the argument list, which also quotes `C:\` correctly.
- The working directory is that of `Code.exe`. With the opened folder, VS Code would keep it from being renamed or deleted.
- `ELECTRON_RUN_AS_NODE` and all `VSCODE_*` variables are removed from the environment. They are present when fex was started from VS Code's terminal, and the first one makes `Code.exe` run as Node.js without a window.

### 3. Place the button on the right of the command bar

It sits left of Preview and docks to the right, so it stays in place when the git buttons appear. It has no text, only the icon of `Code.exe` through the existing `ItemIcon`, with a code symbol if that cannot be loaded. The name is the tooltip.

Placing it next to View was rejected because it would move with the git buttons. A text label was rejected because the bar already drops labels when space is short.

`FileCommandBar.Update` enables it when the tab shows a `FolderLocation`. The icon is dimmed while disabled, because the disabled style only affects text.

### 4. New tabs use the shown location

`AppCommand.NewTab` opens `tab.Location`. A navigation that is still pending is not copied, because it may fail. The existing fallback to This PC covers folders that are gone. Its error message was removed again while This PC was loading; that is fixed as part of this change. Which view is used already depends on the folder.

### 5. Draw a symbol on top of the Windows folder icon

`FolderItem` gets an optional symbol (none, person, picture), which only Quick access sets. Both `ItemIcon` and `FileListView` draw it over the folder icon through one shared helper, using glyphs from the icon font the app already uses. Windows delivers icons whose colors are not multiplied with their alpha, which left specks at the edges of all icons and most visibly of VS Code's; `ShellImages` now converts them.

Symbols are drawn as text, so they are sharp at every size and need no entry in `ImageCache`.

Alternatives considered:

- **Icons from `imageres.dll`:** the obvious candidates show the plain folder (123) or already stand for Pictures (113). Resource numbers are also not documented.
- **Own image files:** more work for several sizes, and they would not follow the folder's look in Windows.
- **Setting the symbol by path everywhere:** would change icons in the folder tree and in lists, where they should match Explorer.

The symbol uses a fixed dark color, because the folder behind it is yellow in both themes.

### 6. Recognize default folders by comparing locations

At the start, the app asks Windows for the current paths of the four default folders and compares pins with them. This gives both the symbols and the pin marks. A stored flag was rejected: existing settings lack it, and it would become wrong when a default is unpinned and pinned again.

The paths are requested without checking that they exist (`KF_FLAG_DONT_VERIFY`), so that a folder redirected to an unreachable server cannot delay the start. `ForQuickAccess` keeps its check, because the first start must leave out missing folders. The paths are passed into `AppServices`, so tests can use temporary folders.

### 7. Keep the pin at the right edge

Rows with a pin fill the width of the pane, with the pin docked to the right and the name shortened. The other rows stay as they are, so that deep trees can still be scrolled sideways if that works today.

The pin is not a button and lets clicks through to the row. Screen readers get it as additional help text, so that the name stays the folder's name.

## Risks / Trade-offs

- [`add-git-integration` changes the same files at the same time] → Start after its command bar work (task 3.1) is finished, or work in a separate worktree and merge.
- [The symbol may be unreadable at 16 pixels] → Task 2.3 checks pictures at 100%, 150% and 200% before the change is done. If needed, enlarge the symbol at small sizes.
- [Per-user installations may be registered differently] → The third step finds the default folder. A per-user installation in a folder of its own depends on the registration and stays unverified unless one is available for testing.
- [Explorer also marks its default folders with a pin, as far as we know] → Deliberate difference, confirmed by the user with the proposal.
- [A slow network folder is now read once more for each new tab] → Tabs load in the background and can be cancelled, as today.
