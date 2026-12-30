# Tasks

Groups 1 to 3 are one commit each. All tests pass after every group. Tests run headless or on an invisible desktop.

## 1. Tests beside the projects

- [x] 1.1 Count the tests per project and measure the start, the size and the 100,000 files of the current build; verify the values are noted for comparison
- [x] 1.2 Move the four test projects to `src`, their build settings into `src/Directory.Build.props`, and adjust `fex.slnx` and links between projects; verify the same number of tests runs and passes, and the published app contains nothing from the tests
- [x] 1.3 Correct paths to `tests` in code and `docs`; verify a search finds no reference to the old folder outside of archived changes

## 2. Slices

- [x] 2.1 Divide `ShellContracts.cs` and move the core into the slices of design decision 1; verify core tests pass and Git shows the files as moved
- [x] 2.2 Move `Fex.Windows` into the same slices; verify its tests pass
- [x] 2.3 Move the app into the slices; verify `Services` and `Panes` are gone, its tests pass, and pictures of the window in light and dark are unchanged
- [x] 2.4 Move the tests into the slices they test; verify the number of tests is the same as in 1.1
- [x] 2.5 Write the rules for the layout into `openspec/config.yaml`; verify `openspec instructions` returns them

## 3. Start with Servus

- [ ] 3.1 Add the packages with fixed versions, and leave `aspnetcorev2_inprocess.dll` out of the output; verify the published app starts without it and publishing gives no new warnings
- [ ] 3.2 Add a setup container per slice, and one for the actor system with the two lasting actors; verify a test creates every registered service, and the log level is that of today
- [ ] 3.3 Replace `AppServices` and `ShellServices` in the windows and their parts; verify both are gone and all app tests pass with the containers of the real program
- [ ] 3.4 Start the host in `Program` as in design decision 3; verify tests cover a second start without a host, a failing start with a message, and that nothing of the UI is created on another thread
- [ ] 3.5 End in the order of design decision 7; verify a test covers the order, and that an update is only installed after the host has stopped
- [ ] 3.6 Extend `ProjectDependencyTests` to the app; verify it fails when the core refers to Servus

## 4. Integration checks

- [ ] 4.1 Check the published app on the invisible desktop: windows, a file operation, Git, a preview, a second start, and signing out of Windows; verify all behave as before
- [ ] 4.2 Measure as in 1.1 and record it in `docs/performance.md`; verify the start stays below 500 ms and its median grows by at most 20 ms, or stop for a decision
