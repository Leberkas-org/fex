using System.Diagnostics;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Extensions.Yaml;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Fex.Previews.BuiltIn;

/// <summary>Shows Markdown files as formatted pages.</summary>
public sealed class MarkdownPreviewPlugin : IPreviewPlugin
{
    /// <summary>Blocks within blocks. What is deeper is left out.</summary>
    internal const int MaxNesting = 8;

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder { MaximumNestingDepth = 32 }
        .UsePipeTables().UseTaskLists().UseEmphasisExtras(EmphasisExtraOptions.Strikethrough).UseAutoLinks().UseYamlFrontMatter()
        .UseAutoIdentifiers(AutoIdentifierOptions.GitHub).Build();

    /// <summary>Text files have priority 0 and take over what this plugin cannot read.</summary>
    public PreviewPluginInfo Info { get; } = new("fex.markdown", "Markdown", [".md", ".markdown"], Priority: 10);

    internal TimeSpan ColorBudget { get; init; } = SyntaxHighlighter.Budget;

    public async Task<PreviewResult> CreatePreview(PreviewRequest request, CancellationToken cancellationToken)
    {
        var (text, isShortened) = await TextPreviewPlugin.Read(request.Path, cancellationToken);
        if (text is null)
            return new PreviewResult.NotSupported();
        text = text.Replace("\r\n", "\n");
        if (isShortened)
        {
            // Better between two blocks than within one.
            var end = text.LastIndexOf("\n\n", StringComparison.Ordinal);
            if (end > text.Length / 2)
                text = text[..end];
        }

        MarkdownDocument page;
        try
        {
            page = Markdown.Parse(text, Pipeline);
        }
        catch (ArgumentException)
        {
            // Too deeply nested.
            return new PreviewResult.NotSupported();
        }

        cancellationToken.ThrowIfCancellationRequested();
        var blocks = await new Reader(new DocumentPictures(request, cancellationToken), ColorBudget, cancellationToken).Read(page, 0);
        return new PreviewResult.Document(blocks, isShortened);
    }

    private sealed class Reader(DocumentPictures pictures, TimeSpan colorBudget, CancellationToken cancellationToken)
    {
        private readonly Stopwatch _coloring = new();

        public async Task<IReadOnlyList<DocumentBlock>> Read(IEnumerable<Block> blocks, int level)
        {
            var result = new List<DocumentBlock>();
            if (level > MaxNesting)
                return [new DocumentBlock.Paragraph([new DocumentRun("...")])];
            foreach (var block in blocks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                switch (block)
                {
                    case HeadingBlock heading:
                        var name = heading.TryGetAttributes()?.Id;
                        await AddText(result, heading.Inline, runs =>
                        {
                            var part = new DocumentBlock.Heading(Math.Clamp(heading.Level, 1, 6), runs, name);
                            name = null;
                            return part;
                        });
                        break;
                    case ThematicBreakBlock:
                        result.Add(new DocumentBlock.Line());
                        break;
                    case HtmlBlock html:
                        await AddHtml(result, html.Lines.ToString());
                        break;
                    case YamlFrontMatterBlock header:
                        await AddCode(result, header.Lines.ToString(), "yaml");
                        break;
                    case CodeBlock code:
                        await AddCode(result, code.Lines.ToString(), (code as FencedCodeBlock)?.Info);
                        break;
                    case ListBlock list:
                        result.Add(await ReadList(list, level));
                        break;
                    case QuoteBlock quote:
                        result.Add(new DocumentBlock.Quote(await Read(quote, level + 1)));
                        break;
                    case Table table:
                        result.Add(await ReadTable(table, level));
                        break;
                    case LinkReferenceDefinitionGroup:
                        break;
                    case ContainerBlock other:
                        result.AddRange(await Read(other, level + 1));
                        break;
                    case LeafBlock { Inline: { } text }:
                        await AddText(result, text, runs => new DocumentBlock.Paragraph(runs));
                        break;
                }
            }

            return result;
        }

        private async Task<DocumentBlock> ReadList(ListBlock list, int level)
        {
            var items = new List<DocumentItem>();
            foreach (var item in list.OfType<ListItemBlock>())
            {
                var task = (item.FirstOrDefault() as ParagraphBlock)?.Inline?.FirstChild as TaskList;
                items.Add(new DocumentItem(await Read(item, level + 1), task?.Checked));
            }

            return new DocumentBlock.BulletList(
                items, list.IsOrdered ? int.TryParse(list.OrderedStart ?? list.DefaultOrderedStart, out var first) ? first : 1 : null);
        }

        private async Task<DocumentBlock> ReadTable(Table table, int level)
        {
            var rows = table.OfType<TableRow>().ToList();
            var count = rows.Count == 0 ? 0 : rows.Max(r => r.Count);
            var columns = new List<DocumentColumn>();
            var cells = new List<IReadOnlyList<DocumentCell>>();
            foreach (var row in rows)
            {
                var read = new List<DocumentCell>();
                foreach (var cell in row.OfType<TableCell>())
                    read.Add(new DocumentCell(await Read(cell, level + 1)));
                while (read.Count < count)
                    read.Add(new DocumentCell([]));
                if (row.IsHeader && columns.Count == 0)
                {
                    columns.AddRange(read.Select((c, i) => new DocumentColumn(
                        c, (i < table.ColumnDefinitions.Count ? table.ColumnDefinitions[i].Alignment : null) switch
                        {
                            TableColumnAlign.Center => DocumentAlignment.Center,
                            TableColumnAlign.Right => DocumentAlignment.Right,
                            _ => DocumentAlignment.Left,
                        })));
                }
                else
                {
                    cells.Add(read);
                }
            }

            while (columns.Count < count)
                columns.Add(new DocumentColumn(new DocumentCell([])));
            return new DocumentBlock.Grid(columns, cells);
        }

        private async Task AddCode(List<DocumentBlock> result, string code, string? language)
        {
            IReadOnlyList<CodeSpan>? spans = null;

            // All blocks of a page share the time.
            if (language is { Length: > 0 } && SyntaxHighlighter.Find(language.Split(' ', ',', '{')[0]) is { } known
                && _coloring.Elapsed < colorBudget)
            {
                _coloring.Start();
                spans = await SyntaxHighlighter.Color(code, known, cancellationToken, colorBudget - _coloring.Elapsed);
                _coloring.Stop();
            }

            result.Add(new DocumentBlock.Code(code, spans is { Count: > 0 } ? spans : null));
        }

        private async Task AddHtml(List<DocumentBlock> result, string html)
        {
            var text = new TextParts(pictures);
            foreach (var part in HtmlText.Read(html))
                await text.Add(part, RunStyle.None, null);
            result.AddRange(text.Finish(runs => new DocumentBlock.Paragraph(runs)));
        }

        private async Task AddText(
            List<DocumentBlock> result, ContainerInline? inline, Func<IReadOnlyList<DocumentRun>, DocumentBlock> create)
        {
            var text = new TextParts(pictures);
            if (inline is not null)
                await text.Add(inline, RunStyle.None, null);
            result.AddRange(text.Finish(create));
        }
    }

    /// <summary>Collects the text of one block. Pictures and some HTML divide it into several.</summary>
    private sealed class TextParts(DocumentPictures pictures)
    {
        /// <summary>Either text or a picture.</summary>
        private readonly List<(List<DocumentRun>? Runs, DocumentBlock.Picture? Picture)> _parts = [];

        /// <summary>The element whose content is left out at the moment.</summary>
        private string? _hidden;

        public IEnumerable<DocumentBlock> Finish(Func<IReadOnlyList<DocumentRun>, DocumentBlock> create)
        {
            foreach (var (runs, picture) in _parts)
            {
                if (picture is not null)
                    yield return picture;
                else if (Trimmed(runs!) is { Count: > 0 } text)
                    yield return create(text);
            }
        }

        private static List<DocumentRun> Trimmed(List<DocumentRun> runs)
        {
            while (runs.Count > 0 && runs[0] is var first && first.Text.TrimStart() is var text && text.Length < first.Text.Length)
            {
                runs.RemoveAt(0);
                if (text.Length > 0)
                    runs.Insert(0, first with { Text = text });
            }

            while (runs.Count > 0 && runs[^1] is var last && last.Text.TrimEnd() is var text && text.Length < last.Text.Length)
            {
                runs.RemoveAt(runs.Count - 1);
                if (text.Length > 0)
                    runs.Add(last with { Text = text });
            }

            return runs;
        }

        private void Add(string text, RunStyle style, string? link)
        {
            if (text.Length == 0 || _hidden is not null)
                return;
            if (_parts.Count == 0 || _parts[^1].Runs is null)
                _parts.Add(([], null));
            var runs = _parts[^1].Runs!;
            if (runs.Count > 0 && runs[^1] is var last && last.Style == style && last.Link == link)
                runs[^1] = last with { Text = last.Text + text };
            else
                runs.Add(new DocumentRun(text, style, link));
        }

        private async Task AddPicture(string address, string description, double? width, RunStyle style, string? link)
        {
            if (_hidden is not null)
                return;
            if (await pictures.Load(address, width) is { } image)
                _parts.Add((null, new DocumentBlock.Picture(image, description, width, link)));
            else
                Add(description.Length > 0 ? description : "Picture", style | RunStyle.MissingPicture, link);
        }

        public Task Add(HtmlText.Part part, RunStyle style, string? link)
        {
            switch (part.Kind)
            {
                case HtmlText.PartKind.Text:
                    Add(part.Text, style, link);
                    break;
                case HtmlText.PartKind.LineBreak:
                    Add("\n", style, link);
                    break;
                case HtmlText.PartKind.Separation when _hidden is null:
                    _parts.Add(([], null));
                    break;
                case HtmlText.PartKind.Picture:
                    return AddPicture(part.Source, part.Text, part.Width, style, link);
            }

            return Task.CompletedTask;
        }

        public async Task Add(ContainerInline container, RunStyle style, string? link)
        {
            // Without calling itself: every unclosed bracket is one more level, and thousands would overflow the stack.
            var open = new Stack<(Inline? Next, RunStyle Style, string? Link)>();
            open.Push((container.FirstChild, style, link));
            while (open.TryPop(out var place))
            {
                if (place.Next is not { } inline)
                    continue;
                (_, style, link) = place;
                open.Push((inline.NextSibling, style, link));
                switch (inline)
                {
                    case LiteralInline literal:
                        Add(literal.Content.ToString(), style, link);
                        break;
                    case CodeInline code:
                        Add(code.Content, style | RunStyle.Code, link);
                        break;
                    case LineBreakInline end:
                        Add(end.IsHard ? "\n" : " ", style, link);
                        break;
                    case HtmlEntityInline entity:
                        Add(entity.Transcoded.ToString(), style, link);
                        break;
                    case AutolinkInline auto:
                        Add(auto.Url, style, link ?? (auto.IsEmail ? "mailto:" + auto.Url : auto.Url));
                        break;
                    case HtmlInline html:
                        await AddTag(html.Tag, style, link);
                        break;
                    case TaskList:
                        break;
                    case LinkInline { IsImage: true } picture:
                        await AddPicture(
                            AddressOf(picture), string.Concat(picture.Descendants<LiteralInline>().Select(l => l.Content.ToString())), null, style, link);
                        break;
                    case LinkInline target:
                        open.Push((target.FirstChild, style, AddressOf(target) is { Length: > 0 } address ? address : link));
                        break;
                    case EmphasisInline emphasis:
                        open.Push((emphasis.FirstChild, style | (emphasis.DelimiterChar == '~' ? RunStyle.Strikethrough
                            : emphasis.DelimiterCount == 1 ? RunStyle.Italic : RunStyle.Bold), link));
                        break;
                    case DelimiterInline delimiter:
                        // It turned out to be only a character.
                        Add(delimiter.ToLiteral(), style, link);
                        open.Push((delimiter.FirstChild, style, link));
                        break;
                    case ContainerInline other:
                        open.Push((other.FirstChild, style, link));
                        break;
                }
            }
        }

        private static string AddressOf(LinkInline link) => link.GetDynamicUrl?.Invoke() ?? link.Url ?? "";

        private Task AddTag(string html, RunStyle style, string? link)
        {
            if (HtmlText.ReadTag(html, 0, out _) is not { Name.Length: > 0 } tag)
                return Task.CompletedTask;
            if (HtmlText.IsHidden(tag))
            {
                // The content of these comes as text between two tags.
                if (!tag.IsEnd)
                    _hidden ??= tag.Name;
                else if (_hidden == tag.Name)
                    _hidden = null;
                return Task.CompletedTask;
            }

            return HtmlText.ToPart(tag) is { } part ? Add(part, style, link) : Task.CompletedTask;
        }
    }
}
