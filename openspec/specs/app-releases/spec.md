# app-releases Specification

## Purpose

Defines how versions of the app are created and published, so that every published release is complete, tested and can be installed.

## Requirements

### Requirement: Release by tag
Pushing a tag made of "v" and a version with three numbers SHALL publish that version without further manual steps. Its notes SHALL list the features and fixes since the previous release.

#### Scenario: Push a version tag
- **WHEN** the tag v0.1.0 is pushed and all steps succeed
- **THEN** version 0.1.0 is public, with its notes and files
- **AND** installed copies with a lower version find it

#### Scenario: Push something else
- **WHEN** a branch or a tag that is not a version is pushed
- **THEN** nothing is released

### Requirement: Publish only complete releases
A release SHALL stay hidden from users until its tests have passed and all its files are uploaded.

#### Scenario: Build fails
- **WHEN** testing, building or uploading fails after the tag was pushed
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
