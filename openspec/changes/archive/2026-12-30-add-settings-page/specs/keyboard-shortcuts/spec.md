# Spec Delta

## ADDED Requirements

### Requirement: Settings shortcut
The system SHALL support F12 to open the settings page, and to close it if it is open.

#### Scenario: Open the settings
- **WHEN** the user presses F12 while the files are shown
- **THEN** the settings page opens

#### Scenario: Close the settings
- **WHEN** the user presses F12 while the settings page is shown
- **THEN** the page closes

#### Scenario: Press F12 in a text field
- **WHEN** a text field such as the filter has the focus and the user presses F12
- **THEN** the settings page opens and the text is kept
