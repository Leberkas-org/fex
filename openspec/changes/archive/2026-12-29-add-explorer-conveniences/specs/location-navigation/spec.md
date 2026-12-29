# Spec Delta

## ADDED Requirements

### Requirement: Mark folders pinned by the user
The navigation pane SHALL show a pin at the right edge of each Quick access folder except the profile folder, Downloads, Desktop and Screenshots.

#### Scenario: Pin a folder
- **WHEN** the user pins a folder of their own
- **THEN** its row in the navigation pane shows a pin at the right edge

#### Scenario: Default folders
- **WHEN** the default folders are pinned, including after the user unpinned and pinned one again
- **THEN** their rows show no pin

#### Scenario: Narrow pane
- **WHEN** the name of a pinned folder does not fit into the pane
- **THEN** the name is shortened and the pin stays visible

#### Scenario: Click the pin
- **WHEN** the user clicks the pin
- **THEN** the folder opens, as with a click elsewhere on the row

#### Scenario: Screen reader
- **WHEN** a screen reader reaches a folder pinned by the user
- **THEN** it announces the folder's name and that it is pinned
