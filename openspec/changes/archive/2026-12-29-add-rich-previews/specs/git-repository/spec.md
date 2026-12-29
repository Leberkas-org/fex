# Spec Delta

## ADDED Requirements

### Requirement: Show the origin
The branch menu SHALL show the address of the remote `origin` without a password, and open its website in the default browser.

#### Scenario: Repository on GitHub
- **WHEN** the origin is `git@github.com:owner/name.git` and the user chooses it in the branch menu
- **THEN** `https://github.com/owner/name` opens in the default browser

#### Scenario: Origin without a website
- **WHEN** the origin is a folder or its website cannot be known
- **THEN** its address is shown and cannot be chosen

#### Scenario: No origin
- **WHEN** the repository has no origin
- **THEN** the branch menu shows no address
