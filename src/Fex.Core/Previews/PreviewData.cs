using Fex.Previews;

namespace Fex.Core.Previews;

/// <summary>
/// Copies what a plugin returned into plain lists of a limited size. The lists of a plugin could be slow, endless, broken or
/// change later. Here they can do no harm, because this happens on the plugin's own time and not on the UI thread.
/// </summary>
internal static class PreviewData
{
    internal const int MaxCharacters = 200_000, MaxItems = 20_000, MaxSpans = 50_000, MaxDepth = 16;

    /// <summary>Characters of a name, an address or a cell.</summary>
    internal const int MaxShortText = 4000;

    public static PreviewResult Copy(PreviewResult? result)
    {
        var copier = new Copier();
        return result switch
        {
            PreviewResult.Text text => new PreviewResult.Text(
                copier.Text(text.Content), text.IsShortened || copier.IsShortened, text.Spans is null ? null : copier.Spans(text.Spans)),
            PreviewResult.Image image => copier.Image(image) ?? Failed,
            PreviewResult.Table table => copier.Table(table),
            PreviewResult.Properties properties => new PreviewResult.Properties(
                copier.List(properties.Items, p => new PreviewProperty(copier.Short(p.Name), copier.Short(p.Value)))),
            PreviewResult.Document document => copier.Document(document),
            PreviewResult.NotSupported => result,
            PreviewResult.Failed failed => new PreviewResult.Failed(copier.Short(failed.Message)),
            _ => Failed,
        };
    }

    public static PreviewResult Failed { get; } = new PreviewResult.Failed("This file can't be previewed.");

    private sealed class Copier
    {
        private int _items, _characters;

        public bool IsShortened { get; private set; }

        public PreviewResult.Table Table(PreviewResult.Table table)
        {
            var columns = List(table.Columns, Short);
            var rows = List(table.Rows, r => (IReadOnlyList<string>)List(r, Short));
            return new(columns, rows, table.IsShortened || IsShortened);
        }

        public PreviewResult.Document Document(PreviewResult.Document document)
        {
            var blocks = Blocks(document.Blocks, 0);
            return new(blocks, document.IsShortened || IsShortened);
        }

        /// <summary>All lists of a result together have a limit.</summary>
        public List<TResult> List<T, TResult>(IEnumerable<T>? items, Func<T, TResult?> copy)
            where TResult : class
        {
            var copies = new List<TResult>();
            foreach (var item in items ?? [])
            {
                if (_items++ >= MaxItems)
                {
                    IsShortened = true;
                    break;
                }

                if (item is not null && copy(item) is { } copied)
                    copies.Add(copied);
            }

            return copies;
        }

        public string Text(string? text) => Cut(text, MaxCharacters);

        public string Short(string? text) => Cut(text, MaxShortText);

        private string Cut(string? text, int limit)
        {
            text ??= "";
            limit = Math.Min(limit, MaxCharacters - _characters);
            if (text.Length > limit)
            {
                IsShortened = true;
                text = text[..limit];
            }

            _characters += text.Length;
            return text;
        }

        public List<CodeSpan> Spans(IReadOnlyList<CodeSpan> spans) => [.. spans.Take(MaxSpans)];

        public PreviewResult.Image? Image(PreviewResult.Image? image) => image?.Pixels is null ? null : image with { };

        private List<DocumentBlock> Blocks(IReadOnlyList<DocumentBlock>? blocks, int depth)
        {
            if (depth <= MaxDepth)
                return List(blocks, b => Block(b, depth));
            IsShortened = true;
            return [];
        }

        private DocumentBlock? Block(DocumentBlock block, int depth) => block switch
        {
            DocumentBlock.Heading heading => new DocumentBlock.Heading(heading.Level, Runs(heading.Text), heading.Name is null ? null : Short(heading.Name)),
            DocumentBlock.Paragraph paragraph => new DocumentBlock.Paragraph(Runs(paragraph.Text)),
            DocumentBlock.BulletList list => new DocumentBlock.BulletList(
                List(list.Items, i => new DocumentItem(Blocks(i.Blocks, depth + 1), i.IsDone)), list.FirstNumber),
            DocumentBlock.Quote quote => new DocumentBlock.Quote(Blocks(quote.Blocks, depth + 1)),
            DocumentBlock.Code code => new DocumentBlock.Code(Text(code.Text), code.Spans is null ? null : Spans(code.Spans)),
            DocumentBlock.Grid grid => new DocumentBlock.Grid(
                List(grid.Columns, c => new DocumentColumn(Cell(c.Header, depth), c.Alignment)),
                List(grid.Rows, r => (IReadOnlyList<DocumentCell>)List(r, c => Cell(c, depth)))),
            DocumentBlock.Picture picture => Image(picture.Image) is { } image
                ? new DocumentBlock.Picture(image, Short(picture.Description), picture.Width, picture.Link is null ? null : Short(picture.Link))
                : null,
            DocumentBlock.Line => block,
            _ => null,
        };

        private DocumentCell Cell(DocumentCell? cell, int depth) => new(Blocks(cell?.Blocks, depth + 1));

        private List<DocumentRun> Runs(IReadOnlyList<DocumentRun>? runs) =>
            List(runs, r => new DocumentRun(Text(r.Text), r.Style, r.Link is null ? null : Short(r.Link)));
    }
}
