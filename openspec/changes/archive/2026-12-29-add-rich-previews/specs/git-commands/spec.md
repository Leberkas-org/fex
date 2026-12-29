# Spec Delta

## MODIFIED Requirements

### Requirement: Failed commands
When a command fails, the system SHALL show git's own message without credentials contained in addresses. Every command SHALL come to an end, also after an unexpected error.

#### Scenario: Sign-in fails
- **WHEN** a push fails because the sign-in was refused
- **THEN** git's message is shown and the app does not wait for input that the user cannot give

#### Scenario: Unexpected error
- **WHEN** an error in the app itself stops a command
- **THEN** the reason is shown, the command is no longer shown as running, and the next command can start
