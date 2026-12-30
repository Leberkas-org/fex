# Spec Delta

## MODIFIED Requirements

### Requirement: Status bar
The status bar SHALL show the number of items in the folder and, unless the user has turned that off, the number and total size of selected files.

#### Scenario: Select files
- **WHEN** the user selects three files
- **THEN** the status bar shows three selected items and their combined size

#### Scenario: Selection turned off
- **WHEN** the user has turned off the selection in the settings and selects three files
- **THEN** the status bar shows only the number of items
