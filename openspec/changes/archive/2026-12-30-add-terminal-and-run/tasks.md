# Tasks

Build `add-settings-page` first. Tests run headless or on an invisible desktop, and replace everything that would open a window. Trials use harmless scripts in a temporary folder.

## 1. Trial

- [x] 1.1 Try every line of the table in design decision 2 with all names from the specification, in scripts that write their own path and current folder to a file; verify each ran exactly once with the right values, settle the line for batch files, and record the results in `design.md`
- [x] 1.2 Try scripts of all types on a network share such as `\\localhost\c$`; verify the current folder is as specified, or record what is not possible and stop for a decision
- [x] 1.3 With the user, open PowerShell from a published trial program; verify the window comes to the front in the default terminal and outlives the program

## 2. Services

- [x] 2.1 Add the search for the programs of design decision 4; verify tests cover every row and its order, the alias of the store, the `bash` of Windows, and a program that is missing
- [x] 2.2 Start programs with a fresh environment; verify a test with variables of VS Code and Claude Code set in its own process finds none of them in the started one, and that it does find a variable of the user
- [x] 2.3 Add opening PowerShell, starting Claude Code and running a script behind interfaces; verify tests start real scripts of all types without a visible window using the names from 1.1, with a stand-in for Claude Code, and cover a missing script and a missing program
- [x] 2.4 Recognize the mark of downloaded files; verify tests cover zone 3, zone 0, no mark, damaged content and a file system without streams

## 3. Buttons

- [x] 3.1 Search for the programs together with VS Code; verify tests cover installing and removing one while a window is open, and that the start time in `docs/performance.md` still holds
- [x] 3.2 Add both buttons to the command bar; verify headless tests cover hidden, disabled, the shown folder instead of the selected one, errors, accessible names, reaching them with Tab, and a narrow window with the restart button visible

## 4. Run bar

- [x] 4.1 Add the bar to the preview pane; verify headless tests cover each type, a missing program, other files, a script whose text cannot be shown, and that the bar is gone while the next preview loads
- [x] 4.2 Run the shown script from the button; verify tests cover a selection that changes right before the click, Enter and Space on the button, Enter and double-click in the file list, and an error in the tab
- [x] 4.3 Ask before running a downloaded script; verify tests cover agreeing, declining, closing the question, and that "Don't run" is the default
- [x] 4.4 Look at screenshots of the bar and the buttons in light, dark and high contrast; verify nothing is cut off at the smallest window and pane size

## 5. Integration checks

- [x] 5.1 With the user and the published app, open PowerShell and Claude Code, run a script of each type, and close fex meanwhile; verify all windows come to the front and stay open
- [x] 5.2 Walk through every scenario of this change; verify results are recorded in `docs/scenarios.md`
