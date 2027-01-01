# Design

## Context

See `proposal.md` for motivation, `specs/` for behavior and `mockup.html` for the looks. Facts that shape the approach, checked on 2026-12-31 with Claude Code 2.1.358:

- `claude agents --json --all` lists all sessions with `kind` (`background` or `interactive`), `cwd`, `name`, `sessionId`, and for background sessions `id` and `state`. `pid` and `status` are only there while the process lives. One call took 0.8 seconds. The documentation calls it the supported way to read the state from outside.
- The list on this computer contains background sessions without a process that have been `blocked` for months.
- For all five background sessions here, `id` is the beginning of `sessionId`.
- According to the documentation:
  - A supervisor process of Claude Code runs background sessions, independent of any terminal. They end when the computer shuts down, and `claude attach` starts them again with their conversation.
  - The supervisor may end the process of a session that has finished or waited for a message for an hour. One that waits for a permission keeps running.
  - `claude --bg` moves a session into a git worktree before its first edit, unless `worktree.bgIsolation` is `"none"`.
  - `claude --bg` asks whether to trust a new folder, but only in a terminal. Otherwise it fails.
  - A session started without a prompt is `blocked` until it gets one.
- `Terminal` starts console programs with constant commands, names in variables and a fresh environment. `ProgramSearch` finds `claude.exe` or `claude.cmd`.
- `Segments.Of` turns a state into segments without UI. `RepositoryService.FindRoot` finds the repository of a folder.
- The name `Sessions` is taken by the slice that restores windows and tabs.

Tried on 2026-12-31 and 2027-01-01 in an invisible terminal:

- `--bg` starts without a prompt and prints an id. It ignores `--session-id` with a warning.
- In a folder that is not trusted, the question appears if the output goes to the terminal. If the output is piped, `--bg` fails instead.
- With `worktree.bgIsolation` set to `"none"` in a file for `--settings`, an edit changed the folder and created no worktree.
- Hooks in this file run in the session, about a second after the state has changed. `--settings` merges them with other hooks.
- A new session is `idle` and `blocked`, and its name is its id until the first prompt. One with an open question is `waiting` and `blocked` with `waitingFor`. A stopped one has neither `pid` nor `status`, and keeps the state `done` if it had finished.
- With background sessions turned off, `agents --json` and `--bg` print a message and exit with 1.
- A request takes 0.84 seconds and 0.28 seconds of processor time, with and without `--all`.

## Goals / Non-Goals

**Goals:**

- Claude Code alone runs and stores the sessions. fex keeps nothing about them on disk.
- Everything except starting programs can be tested without Claude Code. No automated test starts it.

**Non-Goals:**

- Reading the files below `~/.claude`. Their format is not documented for others.
- An interface for other agents or command line programs.

## Decisions

### 1. Background sessions of Claude Code instead of our own host

fex starts sessions with `claude --bg` and shows them with `claude attach`. A process of our own that keeps terminals alive was rejected: it would have to survive closing, crashes and updates of fex, and Claude Code already has one.

### 2. Start first, then look for the session

The window of the button runs these steps with the existing rules for names in variables:

1. go to the folder and remember the time,
2. `& $env:FEX_PROGRAM --bg --settings $env:FEX_SETTINGS`,
3. if that succeeded, ask `agents --json` for background sessions started since then, and attach to the newest one. One in this folder goes before all others, and the others are only a fallback for paths that PowerShell reads differently.

Everything runs in the visible window, so the question about trust and all errors appear there. Two sessions started in the same folder within about a second can both show the same one. The user has accepted that.

Rejected: an id chosen by fex, which Claude Code ignores; reading the output of `--bg`, because the question about trust then fails; and a name chosen by fex, because it would probably replace the title that Claude Code finds.

### 3. No worktree for sessions from fex

`FEX_SETTINGS` is the path of a small file with `{"worktree":{"bgIsolation":"none"}}` and the hooks of decision 4, which fex writes to its own data folder. The user has pressed a button for this folder and expects the changes there. Changing the settings of the user or the repository was rejected, because it would affect sessions that fex has nothing to do with. The file is used instead of JSON in the argument, because Windows PowerShell damages quotes in arguments.

### 4. Signals, and one slow poll for all windows

`ClaudeSessions` in `Fex.Core/Claude` belongs to the app, not to a window. While a window is active, it asks

- at once when a window becomes active and after fex has started or stopped a session,
- one second after a signal,
- and otherwise 30 seconds after the previous answer.

There is never more than one request. What is asked for meanwhile leads to one more request afterwards. A request ends after 10 seconds. The first one waits until the first window is open and `ProgramSearch` has found Claude Code.

The signals come from hooks in the file of decision 3, for `SessionStart`, `UserPromptSubmit`, `PermissionRequest`, `Notification`, `Stop`, `StopFailure`, `Interrupt` and `SessionEnd`. Each starts `cmd.exe` directly, without blocking Claude, and writes an empty line to one small file in fex's data folder, which fex watches. The path is put in by `cmd.exe` from `APPDATA` with delayed expansion, so that spaces and `&` in it do no harm. The signal says nothing about the session, because the request does.

After an answered question nothing signals, so "needs you" can stay until the turn ends or the next poll. Hooks in the settings of the user would cover all sessions, but were rejected, because fex does not change these settings. A poll every 5 seconds was rejected, because it costs 5% of a processor core.

`Fex.Windows/Claude` runs the program without a window, with the same fresh environment as terminals, and with the system folder as working directory. Watching `~/.claude` instead was rejected, see the non-goals.

### 5. From JSON to states

Parsing uses `JsonDocument`, which works with Native AOT, and one entry with unexpected types does not spoil the others. Unknown fields are ignored, and an entry without `cwd` or `kind` is left out.

| First match | State |
|---|---|
| No `pid` | Not running |
| `status` is `waiting`, or `state` is `blocked` | Needs the user, with `waitingFor` in words if known |
| `status` is `busy`, or `state` is `working` | Working |
| `state` is `done` | Finished |
| Anything else | Ready |

### 6. Available or not

Background sessions count as available once a request has returned a JSON array. Before that, and after three failures in a row, they are not. If the button is pressed before the first answer, it waits for that. A comparison of versions was rejected, because the user can also turn the feature off.

### 7. Which sessions belong to a folder

A pure function takes the folder, the root of its repository and the sessions, and compares whole path parts without case. Sessions in worktrees below the root therefore belong to the repository as well. The window uses the root that `RepositoryModel` already knows. For other tabs, the root is searched once per location with `RepositoryService.FindRoot`, and only if the tab has opened its folder. Until then only the exact folder counts.

### 8. The list

A flyout like the list of running commands, 420 pixels wide, so that it fits into the smallest window. It opens above the segment or below the arrow. Rows are kept by session id and updated in place, so that focus and scroll position survive a poll. The question before stopping a working session replaces the text and buttons of its row, because a dialog would close the flyout.

A view in the side pane was rejected: sessions span all folders, and that pane is about one repository.

### 9. Input from outside

Names and folders are data of other programs. They are shown as plain text on one line. An id is only used if it consists of letters, digits, `-` and `_` and does not begin with `-`. It is passed as an argument or in a variable, never as part of a command.

### 10. Color

Violet stands for Claude, because teal, cream, orange and red have a meaning in the status bar. The segment is strong violet if a session needs the user, and pale otherwise. `Palette` gets both with the contrast of the other segments. Contrast themes use only the marks.

Marks on tabs and in the list have the accent color of Windows, mixed with the color of the text as far as the contrast needs it. The mark of a working session turns, 25 times a second and only while fex is active. It stands still if animations are turned off in Windows.

## Risks / Trade-offs

- [Background sessions are a research preview and may change] → All knowledge about commands and JSON lies in one place in `Fex.Windows/Claude` and `Fex.Core/Claude`. If requests fail, fex behaves as before this change.
- [Two sessions in one folder can disturb each other without worktrees] → Accepted, as with sessions in terminals today.
- [A new session without a prompt may appear as one that needs the user] → Accepted. It does wait for a message.
- [A session that waited for a message for more than an hour may move to those that are not running] → Accepted. Opening it continues the conversation.
- [A session elsewhere that needs the user does not appear in the status bar] → Chosen by the user. The list shows it first, and a tab of its folder has the mark.
- ["In a terminal" is wrong for a session in an editor] → Accepted. Claude Code only reports that it is interactive.
- [Starting a program regularly costs energy] → Every 30 seconds and only while fex is active, which is about 1% of a processor core.
- [Finding repositories for tabs touches slow drives] → Off the UI thread, once per location, and never for tabs that have not opened their folder.

## Migration Plan

Nothing to migrate. The new option is on by default, also for existing settings. Sessions that are running during the update appear in the list.
