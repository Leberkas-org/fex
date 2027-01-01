# Spec Delta

## ADDED Requirements

### Requirement: Tag a commit
The details of a commit SHALL offer to create a tag at that commit.

#### Scenario: Older commit
- **WHEN** the user selects an older commit, chooses "Tag..." and creates a tag
- **THEN** the tag points to the selected commit, its name is shown there, and the current branch and files are unchanged

#### Scenario: Not possible at the moment
- **WHEN** another command is running or an operation is unfinished
- **THEN** "Tag..." is disabled, and it is available again afterwards
