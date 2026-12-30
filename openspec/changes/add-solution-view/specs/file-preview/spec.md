# Spec Delta

## MODIFIED Requirements

### Requirement: Preview pane
The system SHALL offer a preview pane that can be shown, hidden and resized, and that previews the selected file.

#### Scenario: Select a file
- **WHEN** the preview pane is visible and the user selects a supported file
- **THEN** the pane shows a preview of that file

#### Scenario: No single file selected
- **WHEN** nothing, several items or a folder is selected outside a repository, and the folder has no solution
- **THEN** the pane shows a neutral message instead of a preview

#### Scenario: No single file selected in a repository
- **WHEN** nothing, several items or a folder is selected inside a git repository
- **THEN** the pane shows the repository instead of a preview

#### Scenario: Hidden pane
- **WHEN** the preview pane is hidden
- **THEN** no previews are generated

#### Scenario: No single file selected in a solution
- **WHEN** nothing, several items or a folder is selected outside a git repository, and the folder belongs to a .NET solution
- **THEN** the pane shows the solution instead of a preview
