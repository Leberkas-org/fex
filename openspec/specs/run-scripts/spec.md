# run-scripts Specification

## Purpose

Defines how users run a script they are looking at, with which program it runs, and how they are protected from running one by accident.

## Requirements

### Requirement: Offer to run the previewed script
While the preview pane shows the text of a script the system can run, a bar above it SHALL offer a button to run the script and name the program that will run it.

#### Scenario: Script is selected
- **WHEN** the preview of `build.ps1` is shown
- **THEN** a bar above it offers "Run with PowerShell"

#### Scenario: Other file
- **WHEN** the preview shows a file that is not a script, or no text could be shown
- **THEN** there is no bar and the preview uses the full height

#### Scenario: Select another file
- **WHEN** the user selects another file
- **THEN** the button for the previous script is gone at once, also while the new preview is loading

#### Scenario: Preview pane is closed
- **WHEN** the preview pane is closed
- **THEN** the app offers no button to run scripts

### Requirement: Supported scripts
The system SHALL run `.ps1` with PowerShell, `.bat` and `.cmd` with the Command Prompt, `.py` with Python and `.sh` with Git Bash. It SHALL offer this only if the program is installed.

#### Scenario: Python is not installed
- **WHEN** a `.py` file is previewed and Python is not installed
- **THEN** there is no bar

#### Scenario: Windows offers Python in its store
- **WHEN** Python is not installed and `python` would only open the Microsoft Store
- **THEN** Python counts as not installed

#### Scenario: Only the Linux subsystem has bash
- **WHEN** a `.sh` file is previewed and Git Bash is not installed
- **THEN** there is no bar, also if Windows has its own `bash`

### Requirement: Run in a terminal window
The script SHALL run in a new terminal window with the script's folder as the current one. The window SHALL stay open when the script has ended, so that its output can be read.

#### Scenario: Script ends
- **WHEN** a script has ended, with or without an error
- **THEN** its output stays readable and the user can type further commands

#### Scenario: Unusual names
- **WHEN** the path of the script has spaces, special characters such as `&`, `%`, `!`, `^`, `'`, `;` and `[`, or non-Latin characters
- **THEN** exactly that script runs, and no part of its name is taken for a command

#### Scenario: Script is on a network share
- **WHEN** the script is in a folder such as `\\server\share\tools`
- **THEN** it runs with that folder as the current one, or with a drive letter that stands for it

#### Scenario: Close the app
- **WHEN** the user closes the app while the script is running
- **THEN** the script continues

#### Scenario: Start fails
- **WHEN** the script was deleted in the meantime or its program cannot be started
- **THEN** the tab shows an error with the reason

### Requirement: Run only on purpose
The system SHALL run a script only when the user activates the button. Selecting, previewing and opening a file SHALL behave as before.

#### Scenario: Double-click a script
- **WHEN** the user double-clicks a script
- **THEN** Windows opens it with its default program, as before

#### Scenario: Keyboard
- **WHEN** the user moves the focus to the button and presses Enter or Space
- **THEN** the script runs
- **AND** Enter in the file list still opens the file

### Requirement: Ask before running downloaded scripts
The system SHALL ask for confirmation, every time, before running a script that Windows has marked as coming from the internet. Not running it SHALL be the default answer.

#### Scenario: Downloaded script
- **WHEN** the user presses the button for a script with that mark
- **THEN** the app names the file, says that it was downloaded, and runs it only after the user agrees

#### Scenario: Script without the mark
- **WHEN** the script has no such mark
- **THEN** it runs without a question

### Requirement: Respect the rules of PowerShell
The system SHALL NOT loosen the PowerShell execution policy.

#### Scenario: Policy forbids scripts
- **WHEN** the policy does not allow the script to run
- **THEN** the window shows PowerShell's message and stays open
