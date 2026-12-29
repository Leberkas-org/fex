# Libraries for rich previews

`spikes/Fex.Spikes.Previews`, published with Native AOT, 2026-12-29. Svg.Skia 5.1.1, TextMateSharp 3.0.2 with its grammars,
Markdig 1.8.0, Avalonia 12.2.2, SkiaSharp 3.119.4.

```
dotnet publish spikes/Fex.Spikes.Previews -c Release -r win-x64 -o <folder> -p:TreatWarningsAsErrors=false
<folder>/Fex.Spikes.Previews.exe draw|safety|colors|markdown <output folder>
python scripts/run-hidden.py 90 <folder>/Fex.Spikes.Previews.exe show <output folder>
```

## Size

Measured in copies of fex, each with a call into the library.

| fex.exe | MB | Added |
|---|---|---|
| Today | 28.7 | |
| With Markdig | 29.5 | 0.9 |
| With TextMateSharp and all grammars | 36.6 | 7.9 |
| With Svg.Skia | 38.0 | 9.3 |
| With all three | 46.7 | 18.1 |

No further files are shipped. HarfBuzz is 8.3.1.3 for both Avalonia and Svg.Skia, and text works in both.

## AOT warnings

- TextMateSharp and Markdig: none.
- Svg.Skia: two times IL2026, `TypeDescriptor.GetConverter` in `TransformsService.TryResolveTransformOriginComponent` and
  `SvgGeometryService.GetComputedUnit`. Both convert units in styles. The spike draws such a file correctly with AOT.
  In fex they appear as one IL2104, which has to be allowed because warnings are errors.

## SVG

- First drawing 40-60 ms, the same one again 2-3 ms. A 16 x 16 icon at 800 pixels is sharp.
- **The settings for untrusted content are not enough.** 21 of 22 ways out of a file are closed. `<font-face-uri>` of an SVG
  font still reads files and contacts other computers.
- **A small file can end the app.** 5,000 nested groups overflow the stack, which cannot be caught. 1,000 are fine.
- `Cleaning.cs` solves both: it copies the file without anything that leads out of it, and refuses more than 100 levels or
  200,000 drawn elements, with references followed. After it, none of the 22 ways reaches anything, and chains of 5,000
  references and drawings that multiply themselves are refused within 15 ms.
- Cleaning also removes embedded SVGs, embedded HTML, and clips, masks and filters set in a style sheet. The same as
  attributes of an element are kept.
- Damaged files throw different exceptions, including `NullReferenceException`.

## Syntax colors

| 32K characters | First | Later |
|---|---|---|
| C# | 26 ms | 9 ms |
| Go | 18 ms | 9 ms |

- Loading the list of languages takes 24 ms once. Other languages take up to 120 ms the first time.
- One line of 33,000 characters takes 22 ms.
- All languages of the specification have a grammar, also `Dockerfile` and `Makefile`. None for TOML and Kotlin.
- **Swift gets colors only for some keywords.** TextMateSharp ignores a `repository` inside of another rule, which Swift's
  grammar uses for nearly everything. With these moved to the top level, comments, texts, numbers and types are colored.

## Showing 32K characters of colored C#

Longest time the window does not respond, median. The target is 50 ms. The 8,201 tokens become 2,669 colored spans.

| Way | Wrapped | Not wrapped |
|---|---|---|
| Without colors, as today | 29 ms | 22 ms |
| `Run` per span | 480 ms | 465 ms |
| Spans in the text layout | 148 ms | 147 ms |
| One control per 50 lines, all at once | 77 ms | 62 ms |
| Only the first 80 lines | 8 ms | 7 ms |

Only laying out the visible lines stays far below the target. It needs a control that draws lines itself and has its own
selection, as the file list and the history already do.

## Markdown

32K characters take 4 ms. Tables, alignment, task lists, links, languages of code blocks and GitHub's heading names arrive as
expected. 20,000 nested quotes are refused with an `ArgumentException`.
