# Tasks

Automated tests never start Claude Code and run headless or on an invisible desktop. Trials by hand use a new temporary folder, and stop and remove only the sessions they have started.

## 1. Try Claude Code first

- [x] 1.1 Try the commands of design decisions 2 and 3 in a temporary git repository: `--bg` without a prompt, attaching, trust in a new folder, and an edit with the settings file; verify the edit changes the folder without a worktree and record the results in `design.md`. If one fails, stop and ask the user
- [x] 1.2 Record the JSON of a new, working, waiting, finished, stopped and attached session and of one in a terminal, and the output with `disableAgentView`; verify the table of design decision 5 fits, and keep the outputs without personal data as test files
- [x] 1.3 Measure time and processor time of 20 requests; verify the values are in `docs/performance.md`

## 2. Sessions in the core

- [x] 2.1 Add sessions, states and parsing to `Fex.Core/Claude`; verify tests cover the files from 1.2, unknown values, missing fields, output that is no JSON, a missing name, and refused ids
- [x] 2.2 Add the rule for sessions that belong to a folder and the most urgent state; verify tests cover every scenario of "Sessions that belong to a folder", worktrees below the root, network paths and different case
- [x] 2.3 Add the grouping and order of the list; verify tests cover every scenario of "Order of the list"
- [x] 2.4 Add polling (design decisions 4 and 6); verify tests with a fake clock cover activation, no active window, a signal, several signals during a request, a slow answer, the limit of 10 seconds, one and three failures, and a request after starting and stopping

## 3. Running Claude Code

- [x] 3.1 Add listing and stopping to `Fex.Windows/Claude`; verify tests with a stand-in program cover arguments, environment, no console window, errors, ending after the limit, and `claude.cmd`
- [x] 3.2 Extend `Terminal` with starting a background session and attaching; verify tests with a stand-in program cover all difficult folder names of the existing tests, a failed start that does not attach, the settings file being written again if it is missing, and the command of the hook writing the signal below a folder with spaces, `&` and `%`
- [x] 3.3 Let the Claude Code button start background sessions if they are available, and the old kind otherwise; verify tests cover both, and pressing the button before the first answer

## 4. The list

- [x] 4.1 Add marks and colors to `Appearance`; verify the test for contrast includes the new pairs, and pictures in light, dark and contrast themes
- [x] 4.2 Add the list with groups, labels, "Open", "Stop" with its question, and the way to the folder; verify headless tests cover every scenario of these requirements, including errors in the tab
- [x] 4.3 Keep the list open and the focus in place during updates, and make it usable by keyboard; verify tests cover a session that changes its group, one that disappears, Escape, names for screen readers, and the smallest window
- [x] 4.4 Add the arrow beside the Claude Code button and adjust the widths of the command bar; verify tests cover it being hidden without background sessions, and Powerline off

## 5. Status bar and tabs

- [x] 5.1 Add the segment to `Segments`, `SegmentButton` and `SegmentPanel`; verify tests cover its texts, its place, being left out last in narrow windows, another folder, and switching tabs
- [x] 5.2 Add the option to `StatusBarOptions` and the settings page; verify tests cover the default, settings from before this change, and applying at once in two windows
- [x] 5.3 Add marks to the tabs; verify tests cover the most urgent state, a restored tab that is not touched, a dragged tab, and the name for screen readers

## 6. Integration checks

- [x] 6.1 Run all tests; verify they pass
- [x] 6.2 Publish as Native AOT to `artifacts/publish`; verify there are no warnings and that the start is not slower than the target in `docs/performance.md`
- [ ] 6.3 Walk through every scenario of this change with the published app; verify the results are recorded in `docs/scenarios.md`
