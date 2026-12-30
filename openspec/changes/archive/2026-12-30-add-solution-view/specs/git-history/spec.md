# Spec Delta

## MODIFIED Requirements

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
