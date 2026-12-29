# Spec Delta

## ADDED Requirements

### Requirement: SVG preview
The system SHALL preview SVG files as still pictures that fill the available space without changing their proportions.

#### Scenario: Small icon
- **WHEN** the user selects an SVG with a size of 16 x 16
- **THEN** it is shown enlarged to fit the pane, with sharp edges

#### Scenario: Pane is enlarged
- **WHEN** an SVG is shown and the user makes the pane clearly larger
- **THEN** the picture is drawn again for the new size and is sharp

#### Scenario: Drawing close to the pane color
- **WHEN** the dark theme is active and the user selects a black drawing with a transparent background
- **THEN** it is shown on a light background, so that it is clearly visible

#### Scenario: Damaged SVG
- **WHEN** the selected SVG is not valid
- **THEN** the pane states that the file cannot be previewed

### Requirement: Syntax colors
The system SHALL show source code with syntax colors for at least C#, F#, Go, Rust, Python, Java, JavaScript, TypeScript, C, C++, PHP, Ruby, Swift, SQL, shell scripts, PowerShell, HTML, CSS, JSON, YAML and XML.

#### Scenario: Source file
- **WHEN** the user selects a Go or C# file
- **THEN** its keywords, texts, numbers and comments are shown in different colors

#### Scenario: File recognized by name
- **WHEN** the user selects a file named `Dockerfile` or `Makefile`
- **THEN** it is shown with the colors of its language

#### Scenario: Unknown language
- **WHEN** the user selects a text file of a language without color support
- **THEN** it is shown as plain text

#### Scenario: Coloring takes too long
- **WHEN** a file cannot be colored within a short time
- **THEN** its text is shown without colors instead of an error

### Requirement: Preview colors follow the theme
Syntax colors and formatted documents SHALL follow the Windows theme and SHALL stay readable in every theme.

#### Scenario: Theme changes during a preview
- **WHEN** a source file or formatted document is shown and Windows switches between light and dark
- **THEN** its colors change without selecting the file again

#### Scenario: Contrast theme
- **WHEN** a Windows contrast theme is active
- **THEN** source code is shown in the text color of that theme only

### Requirement: Markdown preview
The system SHALL preview Markdown files as a formatted, read-only page with headings, emphasis, lists, task lists, quotes, tables, code blocks and pictures.

#### Scenario: Project description
- **WHEN** the user selects a `README.md`
- **THEN** the pane shows the formatted page and not its Markdown characters

#### Scenario: Code block with a language
- **WHEN** a page contains a code block marked as `csharp`
- **THEN** the block is shown with the same colors as a C# file

#### Scenario: Copy from the page
- **WHEN** the user selects text within a paragraph or code block and copies it
- **THEN** the clipboard contains that text

#### Scenario: Embedded HTML
- **WHEN** a page contains HTML
- **THEN** its pictures and text are shown and its tags are not

#### Scenario: Very long page
- **WHEN** the user selects a Markdown file too large to preview fully
- **THEN** the beginning is shown with a note that the preview is shortened

### Requirement: Links in documents
Links in a formatted document SHALL be usable with the mouse and the keyboard, and SHALL NOT run or open a local file.

#### Scenario: Web link
- **WHEN** the user activates a link that starts with `http` or `https`
- **THEN** it opens in the default browser

#### Scenario: Address is visible
- **WHEN** the user points at a link
- **THEN** its real address is shown

#### Scenario: Link to a local file
- **WHEN** the user activates a relative link to a file, including a program
- **THEN** fex shows its folder with the file selected and does not open it

#### Scenario: Link to a heading
- **WHEN** the user activates a link to a heading of the same page
- **THEN** the pane scrolls to that heading

#### Scenario: Missing target or other kind of link
- **WHEN** a link points to a missing file, or is neither a web, relative nor heading link
- **THEN** activating it starts nothing and the app stays usable

### Requirement: Previews load nothing from elsewhere
Creating a preview SHALL NOT contact the internet or any computer other than the one holding the selected file.

#### Scenario: Picture from the internet
- **WHEN** a Markdown file contains a picture with a web address
- **THEN** a placeholder with the picture's description is shown and nothing is requested

#### Scenario: Picture next to the file
- **WHEN** a Markdown file contains a relative path to a supported picture
- **THEN** the picture is shown

#### Scenario: Path to another computer
- **WHEN** a Markdown or SVG file refers to a network path or an absolute path
- **THEN** nothing is read from it

#### Scenario: SVG with external content
- **WHEN** an SVG refers to pictures, styles or fonts outside the file
- **THEN** they are left out and the rest is shown

### Requirement: Plugins cannot disturb the app
An error, wrong data or slow work of a preview plugin SHALL NOT end the app or block its windows, as long as the plugin consists of managed code.

#### Scenario: Senseless or endless data
- **WHEN** a plugin returns lists that are endless, contain nothing or are nested without end
- **THEN** the pane shows what is usable or that the file cannot be previewed, and the app keeps running

#### Scenario: Large results
- **WHEN** a plugin returns a long document or a large table
- **THEN** its parts appear one after the other and the window answers all the time

## MODIFIED Requirements

### Requirement: Plugin results are data
A plugin SHALL return its result only as text, image, table, property or formatted document data, which the app displays. The contract SHALL NOT require a plugin to run in the same process as the app.

#### Scenario: Consistent display
- **WHEN** two plugins return text
- **THEN** both are shown with the same fonts, theme, scrolling and shortcuts

#### Scenario: Consistent colors
- **WHEN** a plugin returns text or a document with syntax colors
- **THEN** it states only the meaning of each part, and the app chooses the colors

#### Scenario: Contract crosses a process boundary
- **WHEN** a request and its result are converted to bytes and back
- **THEN** the preview shown is the same as without the conversion
