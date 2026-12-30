using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Fex.App.Appearance;
using Fex.App.Files;
using Fex.Core.Files;
using Fex.Core.Previews;
using Fex.Previews;

namespace Fex.App.Previews;

/// <summary>
/// Shows the preview of one file. Plugins only deliver data, so all previews of a kind look and behave the same.
/// </summary>
public sealed class PreviewPane : Border, IDisposable
{
    /// <summary>Every cell of a table is a control, so tables have to end somewhere.</summary>
    private const int MaxRows = 200, MaxColumns = 30, MaxProperties = 200;

    /// <summary>Rows that are added at once. A whole table would block the window.</summary>
    private const int RowsPerStep = 3;

    private const double ImageMargin = 12;

    private readonly IPreviewSession _session;
    private readonly ContentControl _content = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
    };
    private readonly TextBlock _note = new() { FontSize = 12, Margin = new Thickness(12, 6), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _runText = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer _slow;
    private (string Path, DateTime Modified, long Size)? _file;
    private PreviewRequest? _request;
    private IDisposable? _shown;
    private bool _isScaledDown, _isScalable;

    private readonly Func<string, string?> _runnerOf;
    private readonly Border _runBar;
    private string? _script;

    /// <param name="runnerOf">The program that runs a file if it is a script, or null.</param>
    public PreviewPane(PreviewService previews, Action<Action> post, Func<string, string?> runnerOf)
    {
        _runnerOf = runnerOf;
        _session = previews.Open(update => post(() => OnUpdate(update)));
        _slow = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _slow.Tick += (_, _) =>
        {
            _slow.Stop();
            ShowMessage("Loading preview...");
        };
        _note.Themed(TextBlock.ForegroundProperty, "SecondaryText");
        _note.IsVisible = false;
        DockPanel.SetDock(_note, Dock.Bottom);
        BorderThickness = new Thickness(1, 0, 0, 0);
        this.Themed(BackgroundProperty, "Content").Themed(BorderBrushProperty, "Line");
        AutomationProperties.SetName(this, "Preview");
        ActualThemeVariantChanged += (_, _) =>
        {
            // Its background depends on the theme.
            if (_isScalable && _request is { } request)
                Request(request.Path);
        };
        Run = Ui.FlatButton(
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Ui.Glyph("\uE768"), _runText } },
            () =>
            {
                if (_script is not null)
                    RunRequested?.Invoke(_script);
            });
        Run.Height = 32;
        Run.Padding = new Thickness(10, 0);
        _runBar = new Border
        {
            IsVisible = false, Height = 40, Padding = new Thickness(6, 0), BorderThickness = new Thickness(0, 0, 0, 1),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { Run } },
        }.Themed(BorderBrushProperty, "Line");
        _runBar.SizeChanged += (_, _) => ShowRunner(_script);
        DockPanel.SetDock(_runBar, Dock.Top);
        Child = new DockPanel { Children = { _runBar, _note, _content } };
        ShowMessage(Neutral);
    }

    /// <summary>The user follows a link in a document. With the path of the document and the address as it is in there.</summary>
    public event Action<string, string>? LinkActivated;

    /// <summary>The user wants to run the script that is shown. With its path.</summary>
    public event Action<string>? RunRequested;

    /// <summary>Above the text of a script.</summary>
    internal Button Run { get; }

    internal bool CanRun => _runBar.IsVisible;

    internal const string Neutral = "Select a file to preview.";

    private const string CannotPreview = "This file can't be previewed.";

    internal Control? Shown => _content.Content as Control;

    internal string? Message => (Shown as TextBlock)?.Text;

    internal string? Note => _note.IsVisible ? _note.Text : null;

    /// <summary>Does nothing if this version of the file is already shown.</summary>
    /// <param name="file">Null if there is not exactly one file to show.</param>
    public void Show(FolderItem? file)
    {
        (string, DateTime, long)? key = file is null ? null : (file.Path, file.Modified, file.Size);
        if (key == _file)
            return;
        var isSameFile = _file?.Path == file?.Path;
        _file = key;
        if (file is null)
        {
            _slow.Stop();
            _request = null;
            _session.Show(null);
            ShowMessage(Neutral);
            return;
        }

        // A changed file stays visible until its new preview is there. Another file's preview must not.
        if (!isSameFile)
            Clear();
        Request(file.Path);
    }

    private void Request(string path)
    {
        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var space = Space(Bounds.Size);
        _request = new PreviewRequest(
            path,
            (int)(space.Width * scaling),
            (int)(space.Height * scaling),
            scaling,
            ActualThemeVariant == ThemeVariant.Dark);
        if (Shown is null)
            _slow.Start();
        _session.Show(_request);
    }

    /// <summary>What an image can use: without its margin and the note below.</summary>
    private static Size Space(Size pane) =>
        new(Math.Max(pane.Width - 2 * ImageMargin - 1, 200), Math.Max(pane.Height - 2 * ImageMargin - 28, 200));

    private void OnUpdate(PreviewUpdate update)
    {
        // It may have been on its way while another file was selected.
        if (!ReferenceEquals(update.Request, _request))
            return;
        _slow.Stop();
        try
        {
            Show(update);
        }
        catch (Exception)
        {
            // The data comes from a plugin. Whatever is wrong with it means the same to the user.
            ShowMessage(CannotPreview);
        }
    }

    private void Show(PreviewUpdate update)
    {
        switch (update)
        {
            case { Status: PreviewStatus.Unsupported }:
                ShowMessage("No preview available.");
                break;
            case { Status: PreviewStatus.TimedOut }:
                ShowMessage("The preview took too long.");
                break;
            case { Result: PreviewResult.Text text }:
                ShowText(text);
                ShowRunner(update.Request.Path);
                break;
            case { Result: PreviewResult.Image image }:
                ShowImage(image);
                break;
            case { Result: PreviewResult.Table table }:
                ShowTable(table);
                break;
            case { Result: PreviewResult.Document document }:
                ShowDocument(document, update.Request.Path);
                break;
            case { Result: PreviewResult.Properties properties }:
                ShowProperties(properties);
                break;
            case { Result: PreviewResult.Failed failed }:
                ShowMessage(failed.Message);
                break;
        }
    }

    private void Clear() => Set(null);

    private void Set(Control? control, string? note = null)
    {
        _content.Content = control;
        _note.Text = note;
        _note.IsVisible = note is not null;
        _isScaledDown = _isScalable = false;
        _shown?.Dispose();
        _shown = null;
        ShowRunner(null);
    }

    /// <summary>Looks again whether the shown script can be run, after a program was installed or removed.</summary>
    public void UpdateRunner() => ShowRunner(_script);

    /// <param name="script">The file whose text is shown, or null.</param>
    private void ShowRunner(string? script)
    {
        _script = script;
        var runner = script is null ? null : _runnerOf(script);
        _runBar.IsVisible = runner is not null;
        var name = $"Run with {runner}";
        _runText.Text = _runBar.Bounds.Width is > 0 and < 200 ? "Run" : name;
        ToolTip.SetTip(Run, name);
        AutomationProperties.SetName(Run, name);
        AutomationProperties.SetHelpText(Run, script is null ? "" : Path.GetFileName(script));
    }

    private void ShowMessage(string message) => Set(new TextBlock
    {
        Text = message,
        Margin = new Thickness(16),
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    }.Themed(TextBlock.ForegroundProperty, "SecondaryText"));

    private void ShowText(PreviewResult.Text text)
    {
        var note = text.IsShortened ? "Only the beginning of the file is shown." : null;
        if (text.Spans is { Count: > 0 } spans)
        {
            Set(
                new ScrollViewer
                {
                    Content = new CodeView(text.Content, spans, new Thickness(12, 8)),
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                },
                note);
            return;
        }

        var block = new SelectableTextBlock
        {
            Text = text.Content,
            FontFamily = CodeView.Font,
            FontSize = 12,
            Padding = new Thickness(12, 8, 18, 8),
            TextWrapping = TextWrapping.Wrap,
        }.Themed(TextBlock.ForegroundProperty, "Text");
        Set(
            new ScrollViewer { Content = block, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
            note);
    }

    private void ShowImage(PreviewResult.Image image)
    {
        if (ToBitmap(image) is not { } bitmap)
        {
            ShowMessage(CannotPreview);
            return;
        }

        Set(
            new Image
            {
                Source = bitmap,
                Margin = new Thickness(ImageMargin),
                Stretch = Stretch.Uniform,
                StretchDirection = image.IsScalable ? StretchDirection.Both : StretchDirection.DownOnly,
            },
            $"{image.OriginalWidth} x {image.OriginalHeight}");
        _shown = bitmap;
        _isScaledDown = image.Width < image.OriginalWidth;
        _isScalable = image.IsScalable;
    }

    private void ShowDocument(PreviewResult.Document document, string path)
    {
        const string shortened = "Only the beginning of the file is shown.";
        var view = new DocumentView(document);
        view.Failed += () =>
        {
            if (ReferenceEquals(Shown, view))
                ShowMessage(CannotPreview);
        };
        view.LinkActivated += address => LinkActivated?.Invoke(path, address);
        Set(view, view.IsShortened ? shortened : null);
        _shown = view;
        view.Completed += () =>
        {
            if (view.IsShortened && ReferenceEquals(Shown, view))
                (_note.Text, _note.IsVisible) = (shortened, true);
        };
    }

    /// <summary>Null for wrong data, which can come from a plugin. Wrong sizes would read foreign memory.</summary>
    internal static Bitmap? ToBitmap(PreviewResult.Image image) =>
        image.Format != PreviewPixelFormat.Bgra32Premultiplied || image.Width <= 0 || image.Height <= 0
            || image.Stride < image.Width * 4L || image.Pixels.LongLength < (long)image.Stride * image.Height
            ? null
            : ImageCache.ToBitmap(new PixelImage(image.Width, image.Height, WithoutPadding(image)));

    private static byte[] WithoutPadding(PreviewResult.Image image)
    {
        var row = image.Width * 4;
        if (image.Stride == row)
            return image.Pixels;
        var pixels = new byte[row * image.Height];
        for (var y = 0; y < image.Height; y++)
            image.Pixels.AsSpan(y * image.Stride, row).CopyTo(pixels.AsSpan(y * row));
        return pixels;
    }

    private void ShowTable(PreviewResult.Table table)
    {
        var columns = Math.Min(table.Columns.Count, MaxColumns);
        var rows = Math.Min(table.Rows.Count, MaxRows);
        var grid = new Grid();
        for (var x = 0; x < columns; x++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto) { MaxWidth = 320 });
            Add(table.Columns[x], x, 0, FontWeight.SemiBold);
        }

        for (var row = 0; row <= rows; row++)
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        var isShortened = table.IsShortened || columns < table.Columns.Count || rows < table.Rows.Count;
        var view = new ScrollViewer { Content = grid, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        Set(view, isShortened ? "Only a part of the table is shown." : null);
        var y = 0;
        AddRows();

        void AddRows()
        {
            if (!ReferenceEquals(Shown, view))
                return;
            for (var end = Math.Min(rows, y + RowsPerStep); y < end; y++)
            {
                for (var x = 0; x < Math.Min(columns, table.Rows[y].Count); x++)
                    Add(table.Rows[y][x], x, y + 1, FontWeight.Normal);
            }

            if (y < rows)
                Dispatcher.UIThread.Post(AddRows, DispatcherPriority.Background);
        }

        void Add(string text, int column, int row, FontWeight weight)
        {
            var cell = new Border
            {
                BorderThickness = new Thickness(0, 0, 1, 1),
                Padding = new Thickness(8, 4),
                Child = new SelectableTextBlock
                {
                    Text = text, FontSize = 12, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis,
                }.Themed(TextBlock.ForegroundProperty, "Text"),
            }.Themed(BorderBrushProperty, "Line");
            Grid.SetColumn(cell, column);
            Grid.SetRow(cell, row);
            grid.Children.Add(cell);
        }
    }

    private void ShowProperties(PreviewResult.Properties properties)
    {
        var list = new StackPanel { Margin = new Thickness(16, 12), Spacing = 10 };
        foreach (var (name, value) in properties.Items.Take(MaxProperties))
        {
            list.Children.Add(new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = name, FontSize = 12 }.Themed(TextBlock.ForegroundProperty, "SecondaryText"),
                    new SelectableTextBlock { Text = value, TextWrapping = TextWrapping.Wrap }
                        .Themed(TextBlock.ForegroundProperty, "Text"),
                },
            });
        }

        Set(new ScrollViewer { Content = list });
    }

    /// <summary>Loads a scaled or scalable image again when there is clearly more space for it.</summary>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var space = Space(e.NewSize);
        if ((_isScaledDown || _isScalable) && _request is { } request
            && (space.Width * request.Scaling > request.Width * 1.2 || space.Height * request.Scaling > request.Height * 1.2))
            Request(request.Path);
    }

    public void Dispose()
    {
        _slow.Stop();
        _request = null;
        _session.Dispose();
        Clear();
    }
}
