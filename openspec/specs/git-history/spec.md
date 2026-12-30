# git-history Specification

## Purpose

Defines the commit graph shown in the preview pane, so the history of a repository can be read next to its files.

## Requirements

### Requirement: Repository in the preview pane
Inside a repository, the preview pane SHALL show the views History and Changes while no file is selected or several items are selected, and beside them the view Solution if the folder has one. A single selected file SHALL show its preview as usual.

#### Scenario: Open a repository
- **WHEN** the preview pane is visible and the user opens a repository without selecting a file
- **THEN** the pane shows the view that was used last, History at first

#### Scenario: Select a file and clear the selection
- **WHEN** the user selects a file and then clears the selection
- **THEN** the pane shows the file's preview, and then the repository again with the same view and scroll position

#### Scenario: Select a folder
- **WHEN** the user selects a folder inside the repository
- **THEN** the pane keeps showing the repository

#### Scenario: Hidden pane
- **WHEN** the preview pane is hidden
- **THEN** neither the history nor the list of changes is read

#### Scenario: Solution was used last
- **WHEN** the user has last used the view Solution and opens a repository with a solution
- **THEN** the pane shows the solution

#### Scenario: Repository without a solution
- **WHEN** the user has last used the view Solution and opens a repository without one
- **THEN** the pane shows History or Changes, whichever was used last, and a later repository with a solution shows Solution again

#### Scenario: Git refuses a repository with a solution
- **WHEN** git refuses to open a repository that has a solution
- **THEN** the views History and Changes show git's message and the view Solution stays usable

### Requirement: Commit graph
The history SHALL show the commits of all local and remote branches as a graph, with each commit's subject and date, and lines connecting it to its parents.

#### Scenario: Merge
- **WHEN** the history contains a merge commit
- **THEN** lines connect it to each of its parents

#### Scenario: Branches and tags
- **WHEN** a branch or tag points to a commit
- **THEN** its name is shown at that commit, and the current branch is distinguishable without relying on color

#### Scenario: Many parallel branches
- **WHEN** the graph needs more width than the pane offers
- **THEN** the graph is limited in width and the subjects stay readable

#### Scenario: Empty repository
- **WHEN** the repository has no commits
- **THEN** the pane states that there are no commits yet

### Requirement: Author pictures
The graph SHALL show a picture of the author at each commit. Without a profile picture it SHALL show the author's initials on a color that is always the same for that author.

#### Scenario: No profile picture
- **WHEN** an author has no profile picture, or it has not loaded yet
- **THEN** their initials are shown and the graph can be used without waiting

#### Scenario: Branch lines
- **WHEN** commits of one author lie on different lines of the graph
- **THEN** each picture has a border in the color of its line

### Requirement: Gravatar only after consent
The system SHALL request profile pictures from Gravatar only after the user has turned them on. The history SHALL offer this once and say what is sent.

#### Scenario: Not decided yet
- **WHEN** the user opens a history for the first time
- **THEN** initials are shown, the offer appears in the pane, and nothing is sent to Gravatar

#### Scenario: Decline
- **WHEN** the user declines the offer
- **THEN** it does not appear again, nothing is sent, and the setting can still be turned on in the branch menu

#### Scenario: Turn off again
- **WHEN** the user turns profile pictures off
- **THEN** no further requests are made, stored pictures are deleted, and initials are shown

### Requirement: Limited profile picture requests
The system SHALL send Gravatar only the hash of an author's email address and the picture size, and only for authors of commits that are shown. A repository SHALL NOT influence which server is contacted.

#### Scenario: Known author
- **WHEN** a picture was requested recently, with or without a result
- **THEN** it is not requested again, also after a restart

#### Scenario: Offline
- **WHEN** Gravatar cannot be reached
- **THEN** initials are shown without an error message

### Requirement: Long histories
The history SHALL show its first commits before the whole history is read, and SHALL load older commits while scrolling.

#### Scenario: Scroll to older commits
- **WHEN** the user scrolls to the end of the loaded commits
- **THEN** older commits are added and the app stays responsive

#### Scenario: New commit while scrolled down
- **WHEN** a commit is added while the user looks at older commits
- **THEN** the commits in view do not jump

### Requirement: Commit details
Selecting a commit SHALL show its full message, author with picture, date, id and changed files. Differences inside files are not shown.

#### Scenario: Select a commit
- **WHEN** the user selects a commit
- **THEN** its details are shown and its id can be copied

#### Scenario: Merge commit
- **WHEN** the user selects a merge commit
- **THEN** the files changed compared to its first parent are shown

### Requirement: Only the current repository is shown
The system SHALL NOT show history of a repository that the active tab has left.

#### Scenario: Late result
- **WHEN** the user moves to another repository while the history is loading
- **THEN** only the history of the new repository is shown

### Requirement: Accessible history
The history SHALL be usable with the keyboard and with screen readers.

#### Scenario: Keyboard
- **WHEN** the history has focus and the user presses the arrow keys
- **THEN** the selection moves between commits

#### Scenario: Screen reader
- **WHEN** a commit is selected
- **THEN** its subject, author, date and branch names are available to assistive technology
