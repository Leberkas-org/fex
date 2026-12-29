# Spec Delta

## ADDED Requirements

### Requirement: Unexpected errors
The app SHALL keep running after an unexpected error in one of its windows, show that it happened, and write the details to a file. It SHALL only end if such errors follow each other without a break.

#### Scenario: Error after a click
- **WHEN** a click causes an unexpected error
- **THEN** the window shows a message with the place of the details and stays usable

#### Scenario: Settings of an earlier version
- **WHEN** the settings file lacks entries that this version knows
- **THEN** the app uses their defaults and keeps all other settings
