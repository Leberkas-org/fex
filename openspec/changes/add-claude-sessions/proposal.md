# Proposal

## Why

A Claude Code session started from fex ends with its terminal window, and fex forgets it at once. Nobody sees in fex that Claude is working in a folder, or that it has been waiting for an answer for some time.

## What Changes

- The Claude Code button always starts a background session and opens it in a terminal window. Closing the window leaves the session running.
- A new list shows all Claude Code sessions on this computer: those that need the user first, then those of the open folder, then the others. It opens from the status bar and from an arrow beside the Claude Code button.
- Background sessions can be opened again and stopped from the list. Sessions that were started otherwise are marked "In a terminal" and only lead to their folder.
- The status bar gets a segment for the running sessions of the open folder, with a switch in the settings.
- Tabs show a mark for the sessions of their folder.
- Without background sessions in Claude Code, the button works as before and nothing else appears.

`mockup.html` shows the result.

Out of scope: a terminal inside fex, keeping PowerShell windows alive, moving a session from a terminal to the background, notifications outside the fex window, and removing sessions from Claude Code's own list.

## Capabilities

### New Capabilities

- `claude-sessions`: which sessions are shown and how, opening and stopping them, marks on tabs, and when fex looks for them.

### Modified Capabilities

- `terminal`: the Claude Code button starts a background session.
- `status-bar`: a new segment, its place when space is short, and its switch.

## Impact

- A new slice `Claude` in `Fex.Core`, `Fex.Windows` and `Fex.App`, with additions to `Programs`, `StatusBar`, `Tabs`, `Files` and `Settings`.
- fex runs `claude agents --json` regularly while one of its windows is active.
- Depends on background sessions of Claude Code, which are a research preview.
- No new packages. One new setting.
