# Tasks

UI tests run headless or on an invisible desktop. No test starts VS Code.

## 1. New tab

- [x] 1.1 Open the active tab's location with the new tab command; verify headless tests cover a folder, This PC, Quick access, a fresh history, filter and selection, and a folder that was deleted, and that `Opening_switching_and_closing` is updated

## 2. Quick access

- [x] 2.1 Provide the current paths of the four default folders without checking that they exist, and pass them into the app's services; verify tests cover the order, a missing folder, and that the pins of the first start are unchanged
- [x] 2.2 Add the symbol to folder items and set it for the pinned profile folder and Screenshots only; verify tests cover the navigation pane, the Quick access page, a moved folder, and the same folders in the tree and in lists without a symbol
- [x] 2.3 Draw the symbol in the navigation pane and the file list with one helper; verify headless pictures of both at 100%, 150% and 200% in light and dark, and look at the small ones for readability
- [x] 2.4 Show the pin at the right edge of folders pinned by the user; verify headless tests cover defaults, a default pinned again, a long name in a narrow pane, a click on the pin, the help text, and that pinning by dragging still works

## 3. VS Code

- [x] 3.1 Find `Code.exe` as in design decision 1, with replaceable registry and folders; verify tests cover each place, their order, an entry whose file is missing, and no installation
- [x] 3.2 Open a folder in a given program without a shell and with a cleaned environment; verify tests with a harmless stand-in program cover a drive root, a network path, spaces, non-Latin characters, the removed variables, the working directory and a program that cannot be started
- [x] 3.3 Search in the background after the first window is shown and when a window is activated; verify tests cover installing and removing while running, and that the start does not wait for the search
- [x] 3.4 Add the button to the command bar; verify headless tests cover hidden, enabled, disabled on This PC and Quick access, the folder that is opened with a subfolder selected, an error, the accessible name, reaching it with Tab, and its place with and without the git buttons in a narrow window

## 4. Integration checks

- [x] 4.1 Publish with Native AOT; verify there are no new warnings and that the start time in `docs/performance.md` still holds
- [x] 4.2 In the published app, open a normal folder and a drive root in the real VS Code, once with fex started from VS Code's terminal, and close fex; verify by hand that VS Code shows the folder and stays open
- [x] 4.3 Walk through every scenario of this change; verify results are recorded in `docs/scenarios.md`, including that per-user installations are untested if none was available
