# Spec Delta

## MODIFIED Requirements

### Requirement: Windows icons
The system SHALL show the same file, folder and drive icons as Windows, including icons registered by installed programs. The only exceptions are the user's profile folder and Screenshots in Quick access, for which Windows has no icon of their own.

#### Scenario: Registered file type
- **WHEN** a folder contains a file type with an icon registered by an installed program
- **THEN** that icon is shown

#### Scenario: Profile folder and Screenshots in Quick access
- **WHEN** the profile folder and Screenshots are pinned
- **THEN** the navigation pane and the Quick access page show them as a folder with a person and a folder with a picture

#### Scenario: Folder was moved
- **WHEN** the user has moved Screenshots to another drive in Windows and pins it there
- **THEN** it has the same icon as at its original place

#### Scenario: The same folders elsewhere
- **WHEN** the profile folder or Screenshots appears in the folder tree, the address bar or the list of its parent folder
- **THEN** it has the icon Windows shows
