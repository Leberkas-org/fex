using System.Text;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Fex.Spikes.Previews;

internal static class Pages
{
    public static void Run()
    {
        var pipeline = new MarkdownPipelineBuilder { MaximumNestingDepth = 32 }
            .UsePipeTables().UseTaskLists().UseEmphasisExtras().UseAutoLinks().UseYamlFrontMatter()
            .UseAutoIdentifiers(Markdig.Extensions.AutoIdentifiers.AutoIdentifierOptions.GitHub).Build();
        const string text = """
            ---
            title: x
            ---
            # Grüße & more

            | Name | Size |
            |:-----|-----:|
            | **a** | 1 |
            | `b`  | [2](https://example.com) |

            - [x] done
            - [ ] open, ~~gone~~, see https://example.com

            ```csharp
            var x = 5;
            ```
            """;
        MarkdownDocument page = null!;
        var first = Report.Time(() => page = Markdown.Parse(text, pipeline));
        var table = page.OfType<Table>().Single();
        var cells = table.Cast<TableRow>().Select(r => string.Join('|', r.Cast<TableCell>().Select(c =>
            string.Concat(c.Descendants<LiteralInline>().Select(l => l.Content.ToString())) + string.Concat(c.Descendants<CodeInline>().Select(i => i.Content)))));
        var rows = string.Join(" / ", cells);
        Report.That($"table: {rows}", rows == "Name|Size / a|1 / b|2");
        Report.That($"alignment: {string.Join(' ', table.ColumnDefinitions.Select(c => c.Alignment))}", table.ColumnDefinitions[1].Alignment == TableColumnAlign.Right);
        Report.That("task list", page.Descendants<TaskList>().Select(t => t.Checked).SequenceEqual([true, false]));
        Report.That("links", page.Descendants<LinkInline>().Count() == 2);
        Report.That("code block with its language", page.OfType<FencedCodeBlock>().Single().Info == "csharp");
        var heading = Markdig.Renderers.Html.HtmlAttributesExtensions.GetAttributes(page.OfType<HeadingBlock>().Single()).Id;
        Report.That($"heading name: {heading}", heading == "grüße--more");

        var large = new StringBuilder();
        while (large.Length < 32 * 1024)
            large.Append(text.AsSpan(22)).Append("\n\n");
        Console.WriteLine($"       first page {first:0} ms, 32K characters: {Report.Range(Enumerable.Range(0, 10).Select(_ => Report.Time(() => Markdown.Parse(large.ToString(), pipeline))))}");
        string deep;
        try { deep = $"{Report.Time(() => Markdown.Parse(new string('>', 20000) + " x", pipeline)):0} ms"; }
        catch (Exception e) { deep = e.GetType().Name + ": " + e.Message; }
        Console.WriteLine($"       20,000 nested quotes: {deep}");
    }
}
