using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Fex.App.Services;
using Fex.Core.Shell;
using Fex.Previews;

namespace Fex.App.Panes;

/// <summary>
/// Shows a formatted page. Adds its parts in several steps, so that a long page does not block the window.
/// </summary>
public sealed class DocumentView : Border, IDisposable
{
    /// <summary>A page comes from a plugin and could have any size.</summary>
    internal const int MaxNesting = 12, MaxParts = 4000, MaxColumns = 30, MaxRows = 200;

    /// <summary>
    /// For one step, including the layout and drawing after it, which take longer than creating the parts. Their number follows
    /// from the time of the step before.
    /// </summary>
    private const int MaxPartsPerStep = 12, SlowStep = 12, FastStep = 6;

    private const int MaxRunsPerText = 150;

    private static readonly FontFamily SymbolFont = new("Segoe UI Symbol");

    private static readonly double[] HeadingSizes = [24, 20, 17, 15, 13, 13];

    private readonly ScrollViewer _scroll;
    private readonly Dictionary<string, Control> _headings = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Bitmap> _bitmaps = [];
    private readonly IEnumerator<bool> _steps;
    private string? _wantedHeading;
    private int _parts, _partsPerStep = 6;
    private long _stepStart;
    private bool _isDisposed;

    public DocumentView(PreviewResult.Document document)
    {
        var panel = new StackPanel { Margin = new Thickness(16, 12), Spacing = 10 };
        _scroll = new ScrollViewer { Content = panel, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Child = _scroll;
        AutomationProperties.SetName(this, "Page");
        IsShortened = document.IsShortened;
        _steps = AddBlocks(panel, document.Blocks, 0).GetEnumerator();
        Step();
    }

    /// <summary>The user follows a link that does not lead to this page. With the address as it is in the file.</summary>
    public event Action<string>? LinkActivated;

    /// <summary>A part cannot be shown. The error is unexpected, because the data has been checked before.</summary>
    public event Action? Failed;

    /// <summary>All parts are there.</summary>
    public event Action? Completed;

    public bool IsComplete { get; private set; }

    /// <summary>Something is missing, either already in the data or because it is too much to show.</summary>
    public bool IsShortened { get; private set; }

    internal ScrollViewer Scroll => _scroll;

    private void Step()
    {
        if (_isDisposed)
            return;
        if (_stepStart != 0)
        {
            _partsPerStep = System.Diagnostics.Stopwatch.GetElapsedTime(_stepStart).TotalMilliseconds switch
            {
                > SlowStep => Math.Max(1, _partsPerStep / 2),
                < FastStep => Math.Min(MaxPartsPerStep, _partsPerStep + 1),
                _ => _partsPerStep,
            };
        }

        _stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
        for (var i = 0; i < _partsPerStep; i++)
        {
            try
            {
                if (_steps.MoveNext())
                    continue;
            }
            catch (Exception) when (Failed is not null)
            {
                Failed();
                return;
            }

            IsComplete = true;
            _wantedHeading = null;
            Completed?.Invoke();
            return;
        }

        // After layout, drawing and input.
        Dispatcher.UIThread.Post(Step, DispatcherPriority.Background);
    }

    // Every part that was added counts as one step.
    private IEnumerable<bool> AddBlocks(Panel panel, IReadOnlyList<DocumentBlock> blocks, int level)
    {
        foreach (var block in blocks)
        {
            if (_parts++ >= MaxParts || level > MaxNesting)
            {
                IsShortened = true;
                yield break;
            }

            switch (block)
            {
                case DocumentBlock.Heading heading:
                    var title = Text(heading.Text, HeadingSizes[Math.Clamp(heading.Level, 1, 6) - 1], FontWeight.SemiBold);
                    title.Margin = new Thickness(0, panel.Children.Count == 0 ? 0 : 8, 0, 0);
                    AutomationProperties.SetHeadingLevel(title, Math.Clamp(heading.Level, 1, 6));
                    panel.Children.Add(title);
                    if (heading.Name is { } name && _headings.TryAdd(name, title) && name.Equals(_wantedHeading, StringComparison.OrdinalIgnoreCase))
                        Dispatcher.UIThread.Post(() => ScrollTo(title), DispatcherPriority.Background);
                    yield return true;
                    break;
                case DocumentBlock.Paragraph paragraph:
                    // The time to lay out a text grows with the number of its parts.
                    foreach (var runs in paragraph.Text.Chunk(MaxRunsPerText))
                    {
                        panel.Children.Add(Text(runs));
                        yield return true;
                    }

                    break;
                case DocumentBlock.Line:
                    panel.Children.Add(new Border { Height = 1, Margin = new Thickness(0, 4) }.Themed(BackgroundProperty, "Line"));
                    yield return true;
                    break;
                case DocumentBlock.Picture picture:
                    panel.Children.Add(Picture(picture));
                    yield return true;
                    break;
                case DocumentBlock.Code code:
                    panel.Children.Add(Code(code));
                    yield return true;
                    break;
                case DocumentBlock.Quote quote:
                    var quoted = new StackPanel { Spacing = 8 };
                    panel.Children.Add(new Border { BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(12, 2, 0, 2), Child = quoted }
                        .Themed(BorderBrushProperty, "Line"));
                    foreach (var step in AddBlocks(quoted, quote.Blocks, level + 1))
                        yield return step;
                    break;
                case DocumentBlock.BulletList list:
                    foreach (var step in AddList(panel, list, level))
                        yield return step;
                    break;
                case DocumentBlock.Grid table:
                    foreach (var step in AddTable(panel, table, level))
                        yield return step;
                    break;
            }
        }
    }

    private IEnumerable<bool> AddList(Panel panel, DocumentBlock.BulletList list, int level)
    {
        var items = new StackPanel { Spacing = 4 };
        panel.Children.Add(items);
        for (var i = 0; i < list.Items.Count; i++)
        {
            if (_parts++ >= MaxParts)
            {
                IsShortened = true;
                yield break;
            }

            var item = list.Items[i];
            var marker = new TextBlock
            {
                Text = item.IsDone switch
                {
                    true => "\u2611",
                    false => "\u2610",
                    _ => list.FirstNumber is { } first ? $"{(long)first + i}." : level % 2 == 0 ? "\u2022" : "\u25E6",
                },
                FontSize = 13, MinWidth = 16, Margin = new Thickness(6, 0, 8, 0),
            }.Themed(TextBlock.ForegroundProperty, "Text");
            if (item.IsDone is { } isDone)
            {
                // Other fonts have a colorful picture for one of the two.
                marker.FontFamily = SymbolFont;
                AutomationProperties.SetName(marker, isDone ? "Done" : "Not done");
            }

            var content = new StackPanel { Spacing = 4 };
            Grid.SetColumn(content, 1);
            items.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { marker, content } });
            yield return true;
            foreach (var step in AddBlocks(content, item.Blocks, level + 1))
                yield return step;
        }
    }

    private IEnumerable<bool> AddTable(Panel panel, DocumentBlock.Grid table, int level)
    {
        var columns = Math.Min(table.Columns.Count, MaxColumns);
        var rows = Math.Min(table.Rows.Count, MaxRows);
        IsShortened |= columns < table.Columns.Count || rows < table.Rows.Count;
        var grid = new Grid();
        for (var x = 0; x < columns; x++)
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto) { MaxWidth = 360 });
        for (var y = 0; y <= rows; y++)
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        panel.Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new Border { BorderThickness = new Thickness(1, 1, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Child = grid }
                .Themed(BorderBrushProperty, "Line"),
        });
        for (var y = 0; y <= rows; y++)
        {
            for (var x = 0; x < columns; x++)
            {
                var cell = y == 0 ? table.Columns[x].Header : x < table.Rows[y - 1].Count ? table.Rows[y - 1][x] : null;
                var content = new StackPanel
                {
                    HorizontalAlignment = table.Columns[x].Alignment switch
                    {
                        DocumentAlignment.Center => HorizontalAlignment.Center,
                        DocumentAlignment.Right => HorizontalAlignment.Right,
                        _ => HorizontalAlignment.Left,
                    },
                };
                var border = new Border { BorderThickness = new Thickness(0, 0, 1, 1), Padding = new Thickness(8, 4), Child = content }
                    .Themed(BorderBrushProperty, "Line");
                if (y == 0)
                    border.Themed(BackgroundProperty, "Bar");
                Grid.SetColumn(border, x);
                Grid.SetRow(border, y);
                grid.Children.Add(border);
                foreach (var step in AddBlocks(content, cell?.Blocks ?? [], level + 1))
                    yield return step;
                if (y == 0)
                {
                    foreach (var text in content.Children.OfType<DocumentText>())
                        text.FontWeight = FontWeight.SemiBold;
                }
            }

            yield return true;
        }
    }

    private DocumentText Text(IEnumerable<DocumentRun> runs, double size = 13, FontWeight weight = FontWeight.Normal)
    {
        var text = new DocumentText(runs, size, weight);
        text.LinkActivated += Activate;
        return text;
    }

    private static Control Code(DocumentBlock.Code code) => new Border
    {
        CornerRadius = new CornerRadius(4),
        BorderThickness = new Thickness(1),
        Child = new ScrollViewer
        {
            Content = new CodeView(code.Text, code.Spans, new Thickness(10, 8)),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        },
    }.Themed(BackgroundProperty, "Bar").Themed(BorderBrushProperty, "Line");

    private Control Picture(DocumentBlock.Picture picture)
    {
        if (PreviewPane.ToBitmap(picture.Image) is not { } bitmap)
            return Text([new DocumentRun(picture.Description.Length > 0 ? picture.Description : "Picture", RunStyle.MissingPicture, picture.Link)]);
        _bitmaps.Add(bitmap);
        var image = new Image
        {
            Source = bitmap,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.Both,
            MaxWidth = picture.Width is > 0 and var width ? width : Math.Max(1, picture.Image.OriginalWidth),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetName(image, picture.Description);
        if (picture.Link is not { } link)
            return image;
        var button = Ui.FlatButton(image, () => Activate(link));
        button.Padding = default;
        button.HorizontalAlignment = HorizontalAlignment.Left;
        ToolTip.SetTip(button, DocumentLink.Describe(link));
        AutomationProperties.SetName(button, picture.Description.Length > 0 ? picture.Description : "Picture");
        return button;
    }

    // Links

    private void Activate(string address)
    {
        if (!address.StartsWith('#'))
        {
            LinkActivated?.Invoke(address);
            return;
        }

        var name = Uri.UnescapeDataString(address[1..]);
        if (_headings.TryGetValue(name, out var heading))
            ScrollTo(heading);
        else if (!IsComplete)
            _wantedHeading = name;
    }

    private void ScrollTo(Control heading)
    {
        if (_scroll.Content is Control content && heading.TranslatePoint(default, content) is { } at)
            _scroll.Offset = new Vector(0, Math.Max(0, at.Y));
    }

    public void Dispose()
    {
        _isDisposed = true;
        _steps.Dispose();
        foreach (var bitmap in _bitmaps)
            bitmap.Dispose();
        _bitmaps.Clear();
    }
}
