# Tasks

UI tests run headless or on an invisible desktop. No test opens a browser or contacts the internet.

## 1. Prove the libraries

- [x] 1.1 Create `spikes/Fex.Spikes.Previews` with Svg.Skia, TextMateSharp and Markdig; verify it publishes with Native AOT and the published program draws an SVG with text, colors C# and Go, and parses a Markdown table
- [x] 1.2 Check in the spike that SVGs cannot reach files or the network through pictures, styles, fonts and XML document types; verify with a local listener and marker files that nothing is requested
- [x] 1.3 Measure the added size per library, the first and later coloring of 32K characters, and the time to show 32K characters with spans; verify `docs/spikes/previews.md` has the numbers, all AOT warnings and the shipped HarfBuzz version
- [x] 1.4 Report the results to the user; verify the user agreed to continue with the three libraries or chose alternatives, and `design.md` matches

## 2. SVG

- [x] 2.1 Add `IsScalable` to `Image` and request again when the pane grows; verify pane tests cover growing, shrinking and images without it
- [x] 2.2 Add the SVG plugin and register it; verify tests cover a 16 x 16 icon, a wide drawing, a missing size, damaged and oversized files, cleaning with every way out and every hostile file of the spike, external content, deleting the file while it is shown, and the way through `SerializingPlugin`; update `ProjectDependencyTests`
- [x] 2.3 Choose the background and request again on theme changes; verify tests cover black, white and colored drawings in light and dark, and look at pictures of the files in `docs/logo`

## 3. Syntax colors

- [x] 3.1 Add spans and `CodeStyle` to the contract; verify `SerializingPlugin` tests keep them and existing plugins compile unchanged
- [x] 3.2 Add the highlighter with language selection, budget and plain fallback; move nested grammar rules to the top level; verify tests cover every language named in the specification, `Dockerfile`, `Makefile`, an unknown language, one very long line, several calls at once, a used-up budget and a cancellation
- [x] 3.3 Add the code brushes to `Palette`; verify a test checks 4.5:1 for each in light and dark, and a single color in contrast themes
- [x] 3.4 Add `CodeView`, which only lays out visible lines, show spans with it and recolor on theme changes; verify headless tests cover colors, selecting and copying with mouse and keyboard, screen reader text, invalid spans and a theme change without a new request

## 4. Markdown

- [x] 4.1 Add `Document` and its blocks to the contract; verify `SerializingPlugin` tests cover every block type, and describe the new results in `docs/preview-plugins.md`
- [x] 4.2 Add the Markdown plugin; verify tests cover every element in the specification, a YAML header, embedded HTML with a script, deep nesting, a shortened file, binary content and other encodings
- [x] 4.3 Load local pictures by the rules of design decision 7; verify tests cover relative, encoded, absolute, network, device, `file:` and web addresses, leaving the share, SVGs, and the limits, and that refused paths are never opened
- [x] 4.4 Add `DocumentView`; verify headless tests cover every block type, selection and copying, wide tables and code, a narrow pane and invalid data, and look at pictures in light, dark and contrast
- [x] 4.5 Add links with mouse, keyboard, tooltip and screen reader names; verify headless tests with a stand-in browser cover web, heading, file, folder, program, missing and other links, and that no local file is ever started

## 5. Integration checks

- [x] 5.1 Publish with Native AOT; verify there are no warnings beyond those accepted in 1.4 and that the start time in `docs/performance.md` still holds
- [x] 5.2 Measure in the published app the time to the first and later previews of a large C# file and a long README, and the longest UI stall; verify stalls stay below 50 ms and the results are in `docs/performance.md`
- [x] 5.3 Hold the arrow key in a folder with SVG, code and Markdown files in the published app; verify the list stays responsive, the last file is shown and no plugin was removed
- [x] 5.4 Walk through every scenario of this change; verify results are recorded in `docs/scenarios.md` and deviations are resolved or accepted by the user

## 6. Problems found during the work

- [x] 6.1 Use defaults for settings that an earlier version did not write; verify the branch menu opens in the published app with such a file
- [x] 6.2 Let every git command end after an unexpected error; verify the next command runs
- [x] 6.3 Keep the app running after unexpected errors and after harmful data of plugins; verify with the original crash and with endless, nested and missing data
- [x] 6.4 Show the origin in the branch menu and open its website; verify SSH, web, local and senseless addresses
