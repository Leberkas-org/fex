# Proposal

## Why

Working on a project often continues in a terminal: running a script, typing a command or starting Claude Code. From fex this takes a detour today, because double-clicking opens many scripts in an editor, and a terminal has to be started elsewhere and moved to the folder.

## What Changes

- A button beside the VS Code button opens PowerShell in the folder of the active tab.
- Another button starts a new Claude Code session there. It is shown only if Claude Code is installed.
- A bar above the preview of a script offers to run it, for `.ps1`, `.bat`, `.cmd`, `.py` and `.sh`. The output appears in a terminal window that stays open.
- fex asks before it runs a script that Windows has marked as downloaded.

Out of scope for this change:

- Passing arguments to scripts, and running them as administrator.
- Showing the output inside fex.
- Choosing another terminal or shell. Windows decides which terminal shows the window.
- Running scripts while the preview pane is closed, and a keyboard shortcut for it.
- Continuing an earlier Claude session, or passing it a file or question.

## Capabilities

### New Capabilities

- `terminal`: opening PowerShell and Claude Code in the current folder.
- `run-scripts`: running the previewed script, with which program, and what protects the user.

### Modified Capabilities

None. `file-preview` still describes previews that only show files; the bar belongs to `run-scripts`.

## Impact

- **Code:** new services in `Fex.Windows` with contracts in `Fex.Core/Shell`, `AppServices`, `FileCommandBar`, `FileCommands` and `PreviewPane`.
- **Dependencies:** none added. PowerShell is part of Windows; Claude Code, Python and Git Bash are optional.
- **Security:** fex can now start scripts. Until now it left that to Windows.
- **Overlap:** `add-settings-page` also changes the command bar, `AppServices` and `ExplorerWindow`, and should be built first.
