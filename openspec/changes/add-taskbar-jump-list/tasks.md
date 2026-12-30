# Tasks

Tests run headless or on an invisible desktop. No automated test writes the Jump List of the installed fex: tests of the Windows part use an app ID of their own and delete its list afterwards. The real one is changed only in 1.1 and group 5, together with the user.

## 1. Trial

- [ ] 1.1 With an installed copy, write one entry for `IVelopackLocator.AppUserModelId` from a throwaway program; verify it appears on the running button, on an icon pinned to the taskbar and in the Start menu, and that a click opens the folder with the focus while fex is closed and running. Record the results in `design.md`, and stop for a decision if the IDs do not match

## 2. Deciding what is shown

- [x] 2.1 Add `ShowJumpList` and `JumpListHidden` to `AppSettings`, and remove a folder from the hidden ones when it is unpinned; verify tests cover an old settings file, a restart, unpinning, pinning again, and that moving a pin keeps it hidden
- [x] 2.2 Add `IJumpList` and the update of design decision 3 to `Fex.Core/JumpList`; verify tests with a stand-in cover order, more pins than entries, no pins, the option off and on, removals of pinned and unpinned folders, and removing, unpinning and pinning again in quick succession

## 3. Writing the Jump List

- [x] 3.1 Add the COM interfaces and the implementation to `Fex.Windows`, on a thread of its own; verify tests with their own app ID cover writing, replacing, emptying and deleting a list
- [x] 3.2 Create the links as in design decision 5; verify tests read back title, tooltip and argument for spaces, umlauts, a drive root, a network path and a very long path, and that each argument reaches a started program unchanged
- [x] 3.3 Handle refusal and other failures; verify tests cover a refused group that is still committed, a failed update followed by a successful one, and an unreachable network folder that causes no delay

## 4. Connecting it to the app

- [x] 4.1 Add the setup container for copies without a test profile and write the list after the first window is shown; verify tests cover a change of pins, a change of the option, and that a source build writes the list and a test profile writes nothing
- [x] 4.2 Add the option to the settings page; verify headless tests cover on, off, a change in a second window, a test profile, and its name and state for screen readers
- [x] 4.3 Delete the list in the uninstall hook; verify tests cover that it is deleted and that an error there or with Windows+E does not prevent the other

## 5. Integration checks

These need the user, because they use an installed copy and the real taskbar.

- [ ] 5.1 Install a package published as Native AOT with this change; verify pins, order, removing an entry, the option, and opening folders with fex closed and running, then update to a second package and verify the entries still work
- [ ] 5.2 Uninstall it; verify the folders are gone from the Jump List of an icon that was pinned to the taskbar
- [x] 5.3 Measure the start of the published app; verify it is not slower than in `docs/performance.md`
- [ ] 5.4 Walk through every scenario of this change; verify results are recorded in `docs/scenarios.md`
