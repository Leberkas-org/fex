# Spec Delta

## ADDED Requirements

### Requirement: Claude sessions segment
The segment SHALL show how many running Claude Code sessions that belong to the open folder need the user. If none does, it SHALL show how many are working, and otherwise how many are running. It SHALL be left out if no running session belongs to the folder. A click SHALL open the list of all sessions.

#### Scenario: One needs the user
- **WHEN** one session of the open folder needs the user and another one is working
- **THEN** the segment says that 1 needs you

#### Scenario: Session elsewhere
- **WHEN** the only session that needs the user belongs to another folder
- **THEN** the segment does not count it

#### Scenario: Change the tab
- **WHEN** the user switches to a tab whose folder has no running session
- **THEN** the segment disappears

#### Scenario: Open the list
- **WHEN** the user clicks the segment
- **THEN** the list opens and also shows the sessions of other folders

## MODIFIED Requirements

### Requirement: Segments
With Powerline on, the status bar SHALL show the number of items and the selection on the left, and on the right in this order: Claude sessions, conflicts, unfinished operation, changes, ahead and behind, branch, free space. A segment without anything to tell SHALL be left out.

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

### Requirement: Narrow windows
If the segments do not fit, the system SHALL leave out free space, then the selection, the unfinished operation, ahead and behind, and the Claude sessions, in this order, and then shorten the branch. The number of items, conflicts, changes and progress SHALL stay visible. Segments SHALL NOT overlap.

#### Scenario: Smallest window during a conflict
- **WHEN** the window has its smallest size and a merge has conflicts
- **THEN** the number of items, the conflicts, the changes and at least the beginning of the branch are shown

#### Scenario: Shortened name
- **WHEN** the name of the branch is shortened
- **THEN** its tooltip shows the full name

### Requirement: Options for Powerline
The settings page SHALL offer the style Colorful or Subtle; the place of the branch as status bar, command bar or both; whether the command bar has Fetch, Pull and Push; and a switch each for selection, ahead and behind, changes with conflicts, unfinished operation, progress, free space and Claude sessions. They SHALL apply at once in all windows and be disabled while Powerline is off.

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

#### Scenario: Turn off the Claude sessions
- **WHEN** the user turns off the Claude sessions
- **THEN** their segment disappears, and the list still opens from the command bar
