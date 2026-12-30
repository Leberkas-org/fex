# Spec Delta

## MODIFIED Requirements

### Requirement: Current branch
The system SHALL show the current branch and how many commits it is ahead of and behind its upstream branch. The settings decide whether they are shown in the status bar, the command bar or both, and whether the status bar shows the numbers.

#### Scenario: Ahead and behind
- **WHEN** the branch has two commits that its upstream lacks and lacks one that its upstream has
- **THEN** the status bar shows the branch name with 2 ahead and 1 behind

#### Scenario: Branch in the command bar
- **WHEN** Powerline is off, or the user has chosen the command bar for the branch
- **THEN** the command bar shows the branch name with the numbers of commits ahead and behind

#### Scenario: No branch
- **WHEN** a commit is checked out directly instead of a branch
- **THEN** the short commit id is shown and marked as not being a branch

#### Scenario: Empty repository
- **WHEN** the repository has no commits yet
- **THEN** the name of the future branch is shown
