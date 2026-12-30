# Tasks

Start after `restructure-into-slices` is finished. All tests pass after every group. Tests run headless or on an invisible desktop.

## 1. Options and segments in the core

- [x] 1.1 Add `StatusBarOptions` to `AppSettings`; verify tests cover the defaults, a `settings.json` from before this change, and saving and loading every option
- [x] 1.2 Add the function from state and options to segments, with texts and spoken names; verify tests cover every state of the mockup, no upstream, no remote, a refused repository, and Powerline off
- [x] 1.3 Read the free space as in design decision 8; verify tests cover This PC, a network share, a late result after changing the drive, and the limit of one read in 5 seconds

## 2. The bar

- [x] 2.1 Add the brushes to `Palette`; verify a test computes a contrast of at least 4.5 for every pair in light and dark, including both colors of the progress
- [x] 2.2 Draw the segments in both styles and in contrast themes; verify with pictures in light, dark and contrast at 100% and 150%
- [x] 2.3 Leave out and shorten segments when space is short; verify a test at 480 px with conflicts and a long branch name
- [x] 2.4 Put the bar into `ExplorerWindow` and keep the plain text for Powerline off; verify tests cover changing the option in a second window
- [x] 2.5 Add keyboard use, names and announcements; verify tests cover one Tab stop, arrow keys, Enter, and that progress is not announced

## 3. Git in the bar

- [x] 3.1 Open the branch menu from the segment, and show the branch and the remote buttons in the command bar according to the options; verify tests cover all three places and Powerline off
- [x] 3.2 Open the menu with Fetch, Pull and Push from ahead and behind; verify tests cover that the click alone starts nothing, and disabled entries during a merge
- [x] 3.3 Ask for the changes while their segment is in effect; verify tests cover the closed pane, the option off, Powerline off, and a minimized window
- [x] 3.4 Show the Changes view on a click; verify tests cover a closed pane, one selected file and several selected files
- [x] 3.5 Share the list of running work between `ActivityBar` and the segment, with progress and canceling; verify tests cover the wait, an unknown percentage, a clone outside a repository, two at once, and the option off
- [x] 3.6 Select all and clear the selection with the left segments; verify a test with an active filter

## 4. Settings page

- [x] 4.1 Add the section "Status bar" with all options as in the mockup; verify tests cover that they apply at once, are disabled with Powerline off and keep their values
- [x] 4.2 Keep the status bar visible below the page, without clicks and focus; verify tests cover both, and the existing tests of the page pass

## 5. Integration checks

- [x] 5.1 Check the published app on the invisible desktop in a real repository: change files, switch the branch, pull with a conflict, abort, clone, and turn Powerline off and on; verify the bar is right after each step
- [x] 5.2 Measure `git-speed`, the time of one read of the changes and the start, and record them in `docs/performance.md`; verify the existing targets hold, or stop for a decision as in design decision 5

## Workflow follow-up

- Archive `add-settings-page` before this change.
