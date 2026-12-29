# Spec Delta

## MODIFIED Requirements

### Requirement: Tab lifecycle
Each window SHALL hold one or more independent tabs that can be opened, closed and switched.

#### Scenario: Open a new tab
- **WHEN** the user opens a new tab with the button or Ctrl+T
- **THEN** a tab showing the same location as the active tab is added at the end and becomes active

#### Scenario: Open a new tab from a page
- **WHEN** the active tab shows This PC or Quick access and the user opens a new tab
- **THEN** the new tab shows the same page

#### Scenario: New tab starts fresh
- **WHEN** the active tab has history, a filter and a selection and the user opens a new tab
- **THEN** the new tab has no history, no filter and no selection
- **AND** the tab it was opened from is unchanged

#### Scenario: Location has become unavailable
- **WHEN** the active tab's folder can no longer be opened and the user opens a new tab
- **THEN** the new tab shows This PC and an error naming the folder

#### Scenario: Open a folder in a new tab
- **WHEN** the user middle-clicks a folder
- **THEN** the folder opens in a new background tab

#### Scenario: Close the last tab
- **WHEN** the user closes the only tab of a window
- **THEN** the window closes
