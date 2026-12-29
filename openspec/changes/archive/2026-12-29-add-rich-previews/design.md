# Design

## Context

See `proposal.md` for the motivation and `specs/file-preview/spec.md` for the behavior.

- Plugins receive a path and return plain, immutable data once. `PreviewPane` turns that data into controls. `SerializingPlugin` in the tests proves that results survive a conversion to bytes.
- `TextPreviewPlugin` already covers `.md` and about 100 code types, decodes them and stops at 32K characters. `.svg` belongs to no plugin.
- `PreviewPane` only shrinks images, and requests a new one when a shrunken image gets clearly more space.
- A plugin has 10 seconds. One with four overdue calls that are still running is removed until the next start.
- The app is published with Native AOT, and Avalonia 12.2.2 ships SkiaSharp 3.119.4.
- The libraries were tried with Native AOT on 2026-12-29. Numbers and findings are in `docs/spikes/previews.md`.

## Goals / Non-Goals

**Goals:**

- Keep plugin results free of controls, colors and callbacks, so that a later proxy still works.
- Keep the window responsive: at most 50 ms per UI stall, as in `docs/performance.md`.
- Treat every previewed file as untrusted.

**Non-Goals:**

- A web view. It would add a browser process, and its content would not follow the contract.
- A general document model. It covers what Markdown needs.

## Decisions

### 1. Libraries, proven by a spike first

| Purpose | Library | Reason |
|---|---|---|
| SVG | Svg.Skia 5.1.1 | Last version built for SkiaSharp 3 (3.119.2). From 5.2.0 it needs SkiaSharp 4, which Avalonia does not use. Declares AOT support |
| Syntax colors | TextMateSharp 3.0.2 and its grammars | VS Code grammars for about 50 languages. Since 3.0 without native code |
| Markdown | Markdig 1.8.0 | Gives a syntax tree, has no dependencies, and is designed for AOT |

All three work with Native AOT and add 18.1 MB. The user accepted this on 2026-12-29. Svg.Skia causes one trim warning about converting units, which the spike showed to be harmless; it is allowed for this library only.

Inkscape as a separate program was considered for SVG and rejected: it needs about 1.5 seconds per picture and has to be installed. Own highlighters were rejected because of the number of languages. SkiaSharp 4 together with Avalonia 12 was rejected as an untested combination.

### 2. Contract additions

- `Text` gets an optional list of spans: start, length and a `CodeStyle` such as `Keyword`, `String`, `Number`, `Comment`, `Type`, `Function`, `Tag` or `Attribute`.
- `Image` gets an optional `IsScalable`, meaning that a larger picture can be requested at any time. The pane then requests again on growth even if the image was not shrunken.
- `Document` is new: a list of blocks and `IsShortened`. Blocks are heading, paragraph, list, quote, code, table, picture and line. Text in blocks consists of runs with emphasis, code and an optional link address. Table cells contain blocks. A picture within a paragraph splits it; one that is not loaded stays in the text as a run with its description.
- Blocks form a closed set of records with type markers for `System.Text.Json`, which is part of .NET, so the contract still has no dependencies.

The pane checks all received data as it does for images: spans outside the text, excessive nesting and wrong picture sizes must not cause errors.

### 3. The app owns the colors

`Palette` gets one brush per `CodeStyle` for light and dark, with a contrast of at least 4.5:1 against the pane. Contrast themes use the text color for all. The pane recolors what it shows when the palette changes. An SVG is requested again instead, because its background depends on the theme.

Returning colors from plugins was rejected because every plugin would need to know the themes.

### 4. Syntax colors are a step of the text plugin

Decoding, binary detection and shortening stay in one place, and the highlighter is also used for code blocks in Markdown.

- The language follows from the extension, or from the name for files such as `Dockerfile`. Project files and XAML use XML.
- A grammar is loaded when it is first needed and then kept.
- TextMateSharp ignores a `repository` inside of another rule, which leaves Swift nearly without colors. Such rules are moved to the top level when a grammar is loaded.
- Coloring has a total budget, initially one second, including waiting for another call. When it is used up, the text is returned without colors. The per-line limit of the library is used as well, so that one very long line cannot block.
- Whether a grammar can be used from several threads is not documented, so one call at a time uses it.

### 5. SVG

- The library's settings for untrusted content are used, but they are not enough: SVG fonts still reach files and other computers, and deeply nested elements overflow the stack, which ends the app. The library therefore only gets a cleaned copy of the file.
- Cleaning drops everything that leads out of the file, scripts, embedded HTML and embedded SVGs. External document types are not resolved. In style sheets, references other than to gradients are dropped, because it is not known which elements they apply to.
- Cleaning refuses more than 100 levels or 200,000 drawn elements, counted with all references followed. Patterns and markers count for every element and point that uses or inherits them. Circles are refused.
- Files above 10 MB are refused. The output is never larger than the requested space.
- The picture is drawn to fit the requested space, larger or smaller than its own size. The note shows its own size.
- If a clear part of the outline, meaning the pixels beside transparent ones, is too close to the pane color, the plugin fills the background with the light or dark color of the other theme. An average over all pixels was tried and hides letters beside a colorful logo.
- Drawing cannot be cancelled halfway. The existing rule for overdue plugins limits the damage of a hostile file.

### 6. Markdown

`MarkdownPreviewPlugin` handles `.md` and `.markdown` with priority 10, above the text plugin. It enables tables, task lists, strikethrough, plain web addresses as links, and GitHub-style heading names. A YAML header becomes a code block. Nesting is limited.

HTML is not interpreted. Tags are removed, their text stays, and `<img>` becomes a picture with its `src`, `alt` and `width`. The content of `<script>` and `<style>` is dropped.

Text is limited to 32K characters as for text files, and shortened between blocks where possible.

### 7. Pictures in Markdown

The plugin reads them itself through the image and SVG code and puts the pixels into the document, scaled to the pane width.

- Only relative paths are used, after decoding, and only if the result stays on the same drive or network share. Absolute, network and device paths and addresses such as `file:` are refused before any file access. Windows would otherwise send the user's sign-in data to a computer named in the file. Symbolic links and junctions on the way from the document to the target are refused for the same reason.
- At most 20 pictures and 32 MB of pixels per document. Further ones, web pictures and unreadable ones become placeholders with their description.

### 8. Showing a document

A `DocumentView` in `Fex.App` builds one control per block in a scrolling panel. Tables and code blocks scroll sideways on their own. The number of blocks and table cells is limited. Controls are added in several steps, so that a long page does not block the window.

Paragraphs use a control derived from `SelectableTextBlock` that finds links by position. Tab moves between links and Enter activates them; screen readers see them as links. Separate link buttons inside the text were rejected because they break wrapping and selection.

### 9. Links

The pane raises an event and the window decides:

- `http` and `https`: opened with the default browser, only after parsing as an absolute address.
- `#name`: scrolls to the heading.
- Relative path: the rules of decision 7, then the window shows the folder with the file selected, reusing the way changed files are shown from the git view.
- Everything else does nothing.

The path given to Windows for opening is therefore always a web address, never a file.

### 10. Colored text is drawn line by line

Laying out 32K characters with colors in one piece blocks the window for about 150 ms, and in several controls at once for 60 to 80 ms. A `CodeView` in `Fex.App` therefore only lays out the lines that are visible, which takes about 8 ms. It is used for text with spans and for code blocks in documents. Text without spans keeps the existing control.

It brings its own selection with the mouse and keyboard, copying, and the text for screen readers. Lines are not wrapped but scroll sideways, because the height of wrapped lines is only known after laying them out.

## Risks / Trade-offs

- [The app gets larger] → Accepted by the user on 2026-12-29.
- [Cleaning may miss a way out of a file or a way to overflow the stack] → The tests keep all ways of the spike. Drawing in a separate process stays possible, because the contract allows it.
- [First colored preview is slow because the grammar is loaded] → Measure it; the budget falls back to plain text, and the next preview has the grammar ready.
- [Svg.Skia stays at 5.1.1 until Avalonia uses SkiaSharp 4] → Note it beside the version, like the existing one for SkiaSharp.
- [Copying across paragraphs is not possible] → Accepted; the user opens the file for that.
- [Raw Markdown is no longer visible in the pane] → Accepted by the user on 2026-12-29.
