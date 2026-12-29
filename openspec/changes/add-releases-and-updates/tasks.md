# Tasks

Tests run headless or on an invisible desktop. No test contacts GitHub. Installing for real is done only in group 6, with the user's agreement.

## 1. Trial

- [ ] 1.1 Add Velopack 1.2.161 and pin `vpk` to the same version as a local tool; verify `dotnet tool restore` works and publishing with Native AOT gives no warnings
- [ ] 1.2 Pack the published app twice with different versions into a scratch folder; verify the setup program, a delta package and no `.pdb` files are there, and record size and file names in `design.md`

## 2. Data folder

- [ ] 2.1 Move the data to `%AppData%\fex`, or `fex-<profile>`, built in one place, and update `spikes/Fex.EndToEnd`; verify a test covers both names and the end-to-end checks pass
- [ ] 2.2 Search code and docs for the old path; verify no reference is left

## 3. Updater

- [ ] 3.1 Run Velopack first in `Main` without installing at startup; verify a second start with an update ready only opens a window, and that the start time in `docs/performance.md` still holds
- [ ] 3.2 Add the update service behind an interface with a replaceable clock; verify tests cover first and repeated search, no newer version, failed search, failed download, an update from an earlier run, a copy that is not installed, and a test profile
- [ ] 3.3 Count running file and git operations; verify tests cover several at once, a failed one and an undo

## 4. Installing

- [ ] 4.1 Add the button to the command bar; verify headless tests cover hidden, shown in all windows and in new ones, disabled during an operation with its reason, the version in the tooltip, the accessible name, reaching it with Tab, and a narrow window
- [ ] 4.2 Restart from the button; verify a test with three windows remembers all of them and asks for a restart
- [ ] 4.3 Install on closing; verify tests cover every row of the table in design decision 4

## 5. Releases

- [ ] 5.1 Add the release-please configuration and manifest; verify a dry run against the repository, or the first run on GitHub, proposes 0.1.0
- [ ] 5.2 Add `release.yml` with both jobs, the version from the tag and minimal permissions; verify the file with a workflow linter and run its publish and pack commands locally
- [ ] 5.3 Describe commit prefixes and how to release in `docs/releasing.md`, including the GitHub setting; verify the steps while doing 6.1

## 6. Integration checks

These need the user: pushing, GitHub settings, merging and installing.

- [ ] 6.1 Release 0.1.0; verify the release was hidden until all files were there, and that running the package job again works
- [ ] 6.2 Install 0.1.0 without administrator rights; verify the Start menu entry, the version shown by Windows, and that settings survive uninstalling and installing again
- [ ] 6.3 Release 0.1.1 and update once with the button and three windows open, and once by closing; verify windows, tabs and settings are kept, and try to start fex while it is being installed
- [ ] 6.4 Walk through every scenario of this change; verify results are recorded in `docs/scenarios.md`
