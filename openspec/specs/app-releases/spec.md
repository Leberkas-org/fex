# app-releases Specification

## Purpose

Defines how versions of the app are created and published, so that every published release is complete, tested and can be installed.

## Requirements

### Requirement: Collect changes for a release
The system SHALL keep one release pull request up to date with the next version and a changelog of the changes since the last release.

#### Scenario: Feature or fix is pushed
- **WHEN** a commit marked as a feature or fix reaches the main branch
- **THEN** the release pull request lists it and shows the resulting version

#### Scenario: Nothing worth releasing
- **WHEN** only commits that do not affect users were pushed since the last release
- **THEN** no release pull request is opened

### Requirement: Derive the version from the changes
The system SHALL number releases by semantic versioning. Before 1.0, features and breaking changes raise the minor version and fixes the patch version.

#### Scenario: Fix
- **WHEN** the last release is 0.1.0 and only fixes follow
- **THEN** the next version is 0.1.1

#### Scenario: Breaking change before 1.0
- **WHEN** the last release is 0.1.0 and a breaking change follows
- **THEN** the next version is 0.2.0

### Requirement: Release by merging
Merging the release pull request SHALL create the tag and publish the release without further manual steps.

#### Scenario: Merge the release pull request
- **WHEN** the release pull request is merged and all steps succeed
- **THEN** the release is public, with its changelog and files
- **AND** installed copies find it

### Requirement: Publish only complete releases
A release SHALL stay hidden from users until its tests have passed and all its files are uploaded.

#### Scenario: Build fails
- **WHEN** testing, building or uploading fails after the merge
- **THEN** the release is not public and installed copies do not find it

#### Scenario: Repeat a failed release
- **WHEN** the failed job is run again and succeeds
- **THEN** the same version is published

### Requirement: Setup program
Every release SHALL contain a setup program that installs the app for the current user on Windows x64 without administrator rights or other prerequisites.

#### Scenario: First installation
- **WHEN** a user without administrator rights runs the setup program
- **THEN** the app is installed, has an entry in the Start menu and can be uninstalled in the Windows settings

#### Scenario: Command in terminals
- **WHEN** the app was installed and the user types "fex" in a terminal opened afterwards
- **THEN** the app starts
- **AND** after uninstalling, the search path of the user is as it was

#### Scenario: Version of the installed app
- **WHEN** the app was installed from a release
- **THEN** Windows shows the version of that release for it
