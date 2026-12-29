# Proposal

## Why

The preview pane shows source code and Markdown as plain text and cannot show SVG files at all. Looking into a repository, where these are the most common files, therefore still means opening another program.

## What Changes

- SVG files are previewed as pictures, sharp at any pane size.
- Source code is previewed with syntax colors for the common languages, including C#, Go, Rust, Python, Java, JavaScript, TypeScript, C and C++.
- Markdown files are previewed as a formatted page with headings, lists, tables, pictures, links and colored code blocks. This replaces the plain text shown today.
- Selecting a file never loads anything from the internet or from another computer the file points to.
- Preview plugins can return a formatted document, and text with syntax colors.
- Added during the work at the user's request: errors in plugins or in the app itself no longer end it, git commands always come to an end, and the branch menu shows the origin and opens its website.

Out of scope for this change:

- A switch between the formatted page and the raw text of Markdown and SVG files. Opening the file shows the raw text.
- Selecting text across several paragraphs of a formatted page.
- Mermaid diagrams, formulas, embedded HTML other than pictures, and animated SVGs.
- Syntax colors for languages without a bundled grammar, such as Kotlin, TOML, Terraform, Protobuf, GraphQL, Vue and Svelte. They stay plain text.
- Line numbers, folding and searching in the preview.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `file-preview`: adds SVG, syntax colors and formatted Markdown, limits what a preview may load, and allows formatted documents as plugin results.
- `git-repository`: shows the origin.
- `git-commands`: commands end after unexpected errors.
- `tabs-and-windows`: unexpected errors do not end the app.

## Impact

- **Code:** the plugin contract in `Fex.Previews.Abstractions`, the plugins in `Fex.Previews.BuiltIn`, and the preview pane and palette in `Fex.App`.
- **Contract:** only additions. Existing plugins keep working.
- **Dependencies:** adds Svg.Skia, TextMateSharp with its grammars, and Markdig, all to `Fex.Previews.BuiltIn`. The published app gets larger; the first task group measures by how much.
- **Overlap:** `add-explorer-conveniences` changes some of the same app files, but not the preview pane or its specification.
