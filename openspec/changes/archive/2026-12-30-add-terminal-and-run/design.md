# Design

## Context

See `proposal.md` for motivation and `specs/` for behavior. Facts that shape the approach, checked on 2026-12-30:

- `VsCode` and `EditorSearch` already find a program in the background when a window is activated, start it with a working directory of its own, and report errors in the tab. `VsCode` removes variables that a VS Code terminal leaves behind.
- A session of Claude Code sets many variables for its child processes, such as `CLAUDECODE` and `CLAUDE_CODE_SESSION_ID`. Others with the same prefix are settings of the user.
- Windows shows a started console program in the default terminal, here Windows Terminal, without fex naming it.
- On this computer, `bash` is found in `C:\Windows\System32` (Linux subsystem) as well as in Git, and `python` also as an alias in `WindowsApps`. PowerShell 7 is not installed. Claude Code is in `%UserProfile%\.local\bin`.
- `PreviewPane` has a note below the content, but nothing above it.
- `ChoiceWindow` makes the first answer the default one.

Tried on 2026-12-30 with scripts of all types and 13 difficult names, on the local disk and on `\\localhost\c$`: all 104 ran exactly once in the right folder, with the commands below. Two obvious ways failed before that:

- Windows PowerShell ignores a working directory with `[` in its name, so the folder is set by a command.
- Git's `bash` takes `'` in an argument for a quote, so the script is handed over in a variable as well.

## Goals / Non-Goals

**Goals:**

- File names never become part of a command line that a shell interprets.
- No test opens a window on the user's desktop or starts Claude Code.

**Non-Goals:**

- A system for plugins or settings that adds further programs.
- Tabs in an existing Windows Terminal window.

## Decisions

### 1. Start console programs directly

fex starts PowerShell or the Command Prompt itself, with the folder as working directory, and leaves the choice of the terminal to Windows. Going through `wt.exe` was rejected: it may be missing, and it reads `;` in its arguments as a separator between commands, also within paths.

### 2. Names travel in variables, not in commands

| What | Started as |
|---|---|
| PowerShell | `powershell -NoExit -Command "Set-Location -LiteralPath $env:FEX_FOLDER"` |
| Claude Code | the same, then `& $env:FEX_PROGRAM` |
| `.ps1` | the same, then `& $env:FEX_SCRIPT` |
| `.py` | the same, then `& $env:FEX_PROGRAM $env:FEX_SCRIPT` |
| `.sh` | the same, then `& $env:FEX_PROGRAM -c 'eval $FEX_RUN'`, which runs `bash` with the converted `$FEX_SCRIPT` |
| `.bat`, `.cmd` | `cmd /s /k ""cmd.exe" %FEX_RUN%"`, where the variable contains `/s /c ""%FEX_SCRIPT%""` |

`powershell` stands for `pwsh.exe` if it is installed. The commands are constant, so no name can be taken for code. It is started without `-ExecutionPolicy`. `-File` was rejected for `.ps1`, because `exit` in the script could close the window.

The Command Prompt replaces variables once per command line. With two of them, the outer one only puts in the inner command, and `%` in a name is never replaced. The inner one also takes the `exit` of a script, so that the window stays open. On a network share, the inner one uses `pushd` and `popd`, which give the folder a drive letter while the script runs.

### 3. A fresh environment

Started programs get the environment that Windows would give a newly started program of the user (`CreateEnvironmentBlock`), not that of fex. This removes the variables of any surrounding session without a list of names, and contains a `PATH` that was changed after fex was started. Programs are searched in the same `PATH`.

Removing known names, as `VsCode` does, was rejected here because the list for Claude Code is long, changes, and mixes with settings of the user. `VsCode` stays as it is.

### 4. Finding the programs

| Program | Places, in this order |
|---|---|
| PowerShell | `pwsh.exe` in `PATH`, then `%ProgramFiles%\PowerShell\7`, then Windows PowerShell in the system folder |
| Claude Code | `claude.exe` or `claude.cmd` in `PATH`, then `%UserProfile%\.local\bin\claude.exe` |
| Python | `py.exe` in `PATH`, then `python.exe` in `PATH`, but not in `WindowsApps` |
| Git Bash | `bin\bash.exe` below the `InstallPath` of `GitForWindows` in the registry, for the user or all users |

`claude.ps1` is never used, because the execution policy could block it. `EditorSearch` becomes general enough to look for all of them at the same moments, off the UI thread.

### 5. The bar belongs to the preview pane

A bar docked above the content is shown together with a text result for a file whose extension has a program, and removed as soon as another file is requested. The button runs the path that belongs to the shown preview, never the current selection, so that a quick change of the selection cannot run a different file. If a file changes on disk, its content at the time of the click runs.

A button in the row of the file list or in the command bar was rejected by the user: above the preview, the script is seen before it is run.

`PreviewPane` only raises an event. `FileCommands` asks, starts and reports errors, like for all other actions on files.

### 6. Downloaded scripts

A mark is the stream `Zone.Identifier` with a zone of 3 or higher. It is read at the click, off the UI thread. If it cannot be read for another reason than being absent, fex asks as well. The question uses `ChoiceWindow` with "Don't run" first.

Asking for every script was rejected: the user sees the content and has pressed a button that says what it does, and a question that always comes is no longer read.

### 7. The buttons in the command bar

Both are icons without text beside the VS Code button. Claude Code shows the icon of its program, like VS Code, with a plain glyph if there is none. The order from the right is preview, VS Code, PowerShell, Claude Code, restart. The widths at which other buttons lose their text are adjusted. In narrow windows the edit commands disappear from the bar, because they have shortcuts and are in the menu of the files, and the run button only says "Run".

## Risks / Trade-offs

- [Scripts in cloned repositories have no mark] → Accepted. The script is visible and the button is explicit. fex does not try to judge content.
- [Only the beginning of a long script is shown] → The existing note says so.
- [The terminal keeps the folder in use, so it cannot be renamed or deleted meanwhile] → Accepted, as with every terminal.
- [The PowerShell profile of the user is slow or prints something] → Accepted, because it is their usual prompt.
- [Python from the Microsoft Store is not recognized without `py`] → Accepted. The alias cannot be told reliably from the one that opens the store.
- [The new window does not come to the front] → Checked in the trial, because Windows Terminal is started by Windows, not by fex.

## Migration Plan

Nothing to migrate. No setting is added.
