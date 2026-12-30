# Tasks

Tests run headless or on an invisible desktop. No test touches the real Windows+E key. The real key is changed only in 1.1 and group 5, with the user's agreement, and is put back afterwards.

## 1. Trial

- [ ] 1.1 With the user, set the override by hand to a published fex; verify Windows+E opens it while it is closed and while it is running, that the new window has the focus, and that deleting the key brings Explorer back
- [ ] 1.2 During the same trial, check Explorer's taskbar button, its "new window" entry and opening a folder from another program; verify the results are recorded in `design.md`, and stop for a decision if Windows+E does not work or anything else changes

## 2. Windows+E service

- [x] 2.1 Add the service to `Fex.Windows` with the three states, turning on and turning off; verify tests on a registry key of their own cover every row of the state table, paths with spaces and different case, a refused change, and that turning off keeps foreign values
- [x] 2.2 Move the check for an installed copy to one place and use it for updates and this service; verify tests cover an installed copy, a build from source and a test profile
- [x] 2.3 Register the uninstall hook; verify tests cover that it returns the key only if it belongs to fex and that an error does not escape, and that a normal start is not slower than in `docs/performance.md`

## 3. Settings page

- [x] 3.1 Add the page as a layer in `ExplorerWindow` with F12, Escape, the close button and the command bar button, and add F12 to the shortcuts in the README; verify headless tests cover opening, closing, F12 in a text field, focus, kept selection, filter and scroll position, and closing by using tabs
- [x] 3.2 Block everything that could reach the hidden files; verify a test goes through all shortcuts with the page open, and others cover extra mouse buttons and drops
- [x] 3.3 Verify by a test that a session saved with the page open comes back without it

## 4. Options

- [x] 4.1 Add the options for files and profile pictures; verify tests cover changes in both directions between page, menus and a second window, and that opening the page leaves profile pictures undecided
- [x] 4.2 Add the list of repositories whose hooks always run; verify tests cover removing one, a deleted folder and the empty list
- [x] 4.3 Add the Windows+E option using a stand-in in `TestShell`; verify tests cover on, off, another program with its name, a failed change, a change made elsewhere while the page is open, and a copy that is not installed
- [x] 4.4 Check names, states, tab order and the smallest window size; verify headless tests cover them, and look at screenshots of the page in light, dark and high contrast

## 5. Integration checks

These need the user: they use an installed copy and the real Windows+E.

- [ ] 5.1 Install a package with this change, turn the option on, press Windows+E with fex closed and running, then update to a second package; verify Windows+E opens the new version
- [ ] 5.2 Turn the option off, and separately uninstall with it on; verify Windows+E opens Explorer both times and no key is left
- [ ] 5.3 Walk through every scenario of this change; verify results are recorded in `docs/scenarios.md`
