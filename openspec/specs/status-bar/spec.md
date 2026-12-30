# status-bar Specification

## Purpose

Defines the status bar with its segments, so that users see the state of the folder and its repository at a glance and reach the matching commands from there.

## Requirements

### Requirement: Segments
With Powerline on, the status bar SHALL show the number of items and the selection on the left, and on the right in this order: conflicts, unfinished operation, changes, ahead and behind, branch, free space. A segment without anything to tell SHALL be left out.

#### Scenario: Repository with changes
- **WHEN** the open folder is in a repository with four changed files, on a branch two commits ahead and one behind
- **THEN** the right side shows 4 changes, 2 ahead and 1 behind, the branch and the free space

#### Scenario: Outside a repository
- **WHEN** the open folder is not inside a repository
- **THEN** no git segments are shown and the left side stays where it was

#### Scenario: Conflicts
- **WHEN** a merge has stopped with two conflicting files
- **THEN** a segment for 2 conflicts and one for the unfinished merge are shown

#### Scenario: Git refuses the repository
- **WHEN** git refuses to open the repository
- **THEN** the segment of the branch says so, and a click on it shows git's message

### Requirement: Ahead and behind segment
The segment SHALL show how many commits the branch is ahead of and behind its upstream, a check mark if it is neither, and say so if the branch has no upstream. It SHALL be left out without a branch or a remote.

#### Scenario: Up to date
- **WHEN** the branch has the same commits as its upstream
- **THEN** a check mark is shown

#### Scenario: New branch
- **WHEN** the repository has a remote and the current branch has no upstream
- **THEN** the segment says that there is no upstream

### Requirement: Branch segment
A click on the branch segment SHALL open the same branch menu as the command bar.

#### Scenario: Switch the branch
- **WHEN** the user clicks the branch and chooses another one
- **THEN** the repository switches to it and the segment shows its name

#### Scenario: No branch
- **WHEN** a commit is checked out directly
- **THEN** the short commit id is shown with another icon than a branch

### Requirement: Remote commands from the status bar
A click on ahead and behind SHALL open a menu with Fetch, Pull and Push. The click alone SHALL NOT start a command.

#### Scenario: Push
- **WHEN** the user clicks the segment and chooses Push
- **THEN** the same happens as with Push in the command bar

#### Scenario: Command not possible
- **WHEN** a merge is unfinished
- **THEN** Pull is disabled in the menu

### Requirement: Show changes from the status bar
A click on the changes, the conflicts or the unfinished operation SHALL show the Changes view, and open the preview pane for it if necessary.

#### Scenario: Pane closed
- **WHEN** the preview pane is closed and the user clicks the changes
- **THEN** the pane opens with the Changes view

#### Scenario: File selected
- **WHEN** the pane shows the preview of a selected file and the user clicks the changes
- **THEN** the selection is cleared and the pane shows the Changes view

### Requirement: Select from the status bar
A click on the number of items SHALL select all shown items. A click on the selection SHALL clear it.

#### Scenario: Select all
- **WHEN** a filter is active and the user clicks the number of items
- **THEN** all items that match the filter are selected

### Requirement: Progress in the status bar
A running git command or clone SHALL be shown with its progress in a segment in place of ahead and behind, without moving the files. A click SHALL list what is running, with a way to cancel where that is possible.

#### Scenario: Slow pull
- **WHEN** a pull runs noticeably long and git reports 55 percent
- **THEN** the segment names the pull and is filled to 55 percent

#### Scenario: Progress unknown
- **WHEN** git reports no percentage
- **THEN** the segment names the command and shows that it is running

#### Scenario: Short command
- **WHEN** a command ends almost at once
- **THEN** no progress appears

#### Scenario: Clone outside a repository
- **WHEN** a clone runs and the open folder is not inside a repository
- **THEN** its progress is shown and it can be canceled

#### Scenario: Several at once
- **WHEN** a fetch and a clone are running
- **THEN** the segment says that two are running, and the list allows canceling each

### Requirement: Free space
The segment SHALL show the free space of the drive that holds the open folder. Reading it SHALL NOT delay the folder or the window.

#### Scenario: After copying files
- **WHEN** the user copies large files into the open folder
- **THEN** the free space is updated within a few seconds after the end

#### Scenario: No single drive
- **WHEN** This PC, Quick access or a network share without a drive letter is open
- **THEN** the segment is left out

### Requirement: Narrow windows
If the segments do not fit, the system SHALL leave out free space, then the selection, the unfinished operation, and ahead and behind, in this order, and then shorten the branch. The number of items, conflicts, changes and progress SHALL stay visible. Segments SHALL NOT overlap.

#### Scenario: Smallest window during a conflict
- **WHEN** the window has its smallest size and a merge has conflicts
- **THEN** the number of items, the conflicts, the changes and at least the beginning of the branch are shown

#### Scenario: Shortened name
- **WHEN** the name of the branch is shortened
- **THEN** its tooltip shows the full name

### Requirement: Distinguishable segments
Every segment SHALL be understandable without its color, and its text SHALL have a contrast of at least 4.5 to 1 in the light and the dark theme.

#### Scenario: Contrast theme
- **WHEN** a Windows contrast theme is active
- **THEN** the segments use only its colors and are separated by borders

### Requirement: Accessible status bar
The segments that can be clicked SHALL be reachable by keyboard and have names that say what they show. Screen readers SHALL announce a changed selection, but not every step of a progress.

#### Scenario: Keyboard only
- **WHEN** the user moves to the status bar with Tab
- **THEN** the arrow keys move between the segments, Enter does the same as a click, and the next Tab leaves the status bar

#### Scenario: Screen reader
- **WHEN** a screen reader reaches the ahead and behind segment
- **THEN** it reads the counts in words instead of arrows

### Requirement: Switch for Powerline
The settings page SHALL have one switch for Powerline, on by default. Off, the status bar SHALL show the number of items and the selection as plain text, the command bar SHALL show the branch with Fetch, Pull and Push, and running commands SHALL appear above the files.

#### Scenario: First start after the update
- **WHEN** the user starts the version with this feature for the first time
- **THEN** Powerline is on

#### Scenario: Turn off
- **WHEN** the user turns Powerline off
- **THEN** all windows change at once, and fex no longer looks for changes while the preview pane is closed

#### Scenario: Turn on again
- **WHEN** the user turns Powerline off and later on again
- **THEN** the other options have the values from before

### Requirement: Options for Powerline
The settings page SHALL offer the style Colorful or Subtle; the place of the branch as status bar, command bar or both; whether the command bar has Fetch, Pull and Push; and a switch each for selection, ahead and behind, changes with conflicts, unfinished operation, progress and free space. They SHALL apply at once in all windows and be disabled while Powerline is off.

#### Scenario: Defaults
- **WHEN** the user has changed nothing
- **THEN** the style is Colorful, the branch is in the status bar, and all switches are on

#### Scenario: Subtle
- **WHEN** the user chooses Subtle
- **THEN** the segments have no filled background and are separated by thin arrows

#### Scenario: Turn off the changes
- **WHEN** the user turns off changes and conflicts
- **THEN** both segments disappear, and fex no longer looks for changes while the preview pane is closed

#### Scenario: Turn off the progress
- **WHEN** the user turns off the progress and starts a long pull
- **THEN** it is shown above the files and can be canceled there

#### Scenario: Hint about large repositories
- **WHEN** the page shows the option for changes
- **THEN** it says that fex checks for changes in the background and that this can be slow in very large repositories
