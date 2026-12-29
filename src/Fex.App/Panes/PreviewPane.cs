using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Fex.App.Services;
using Fex.Core.Folders;
using Fex.Core.Previews;
using Fex.Core.Shell;
using Fex.Previews;

namespace Fex.App.Panes;

/// <summary>
/// Shows the preview of one file. Plugins only deliver data, so all previews of a kind look and behave the same.
/// </summary>
public sealed class PreviewPane : Border, IDisposable
{
    /// <summary>Every cell of a table is a control, so tables have to end somewhere.</summary>
    private const int MaxRows = 200, MaxColumns = 30;

    private static readonly FontFamily CodeFont = new("Cascadia Mono, Consolas");

    private readonly IPreviewSession _session;
    private readonly ContentControl _content = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
    };
    private readonly TextBlock _note = new() { FontSize = 12, Margin = new Thickness(12, 6), TextWrapping = TextWrapping.Wrap };
    private readonly DispatcherTimer _slow;
    private (string Path, DateTime Modified, long Size)? _file;
    private PreviewRequest? _request;
    private Bitmap? _bitmap;
    private bool _isScaledDown;

    public PreviewPane(PreviewService previews, Action<Action> post)
    {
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
        Child = new DockPanel { Children = { _note, _content } };
        ShowMessage(Neutral);
    }

    internal const string Neutral = "Select a file to preview.";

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
        _request = new PreviewRequest(
            path,
            (int)(Math.Max(Bounds.Width, 200) * scaling),
            (int)(Math.Max(Bounds.Height, 200) * scaling),
            scaling,
            ActualThemeVariant == ThemeVariant.Dark);
        if (Shown is null)
            _slow.Start();
        _session.Show(_request);
    }

    private void OnUpdate(PreviewUpdate update)
    {
        // It may have been on its way while another file was selected.
        if (!ReferenceEquals(update.Request, _request))
            return;
        _slow.Stop();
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
                break;
            case { Result: PreviewResult.Image image }:
                ShowImage(image);
                break;
            case { Result: PreviewResult.Table table }:
                ShowTable(table);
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
        _isScaledDown = false;
        _bitmap?.Dispose();
        _bitmap = null;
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
        var block = new SelectableTextBlock
        {
            Text = text.Content,
            FontFamily = CodeFont,
            FontSize = 12,
            Padding = new Thickness(12, 8),
            TextWrapping = TextWrapping.Wrap,
        }.Themed(TextBlock.ForegroundProperty, "Text");
        Set(
            new ScrollViewer { Content = block, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
            text.IsShortened ? "Only the beginning of the file is shown." : null);
    }

    private void ShowImage(PreviewResult.Image image)
    {
        // The data comes from a plugin, and wrong sizes would read foreign memory.
        if (image.Format != PreviewPixelFormat.Bgra32Premultiplied || image.Width <= 0 || image.Height <= 0
            || image.Stride < image.Width * 4L || image.Pixels.LongLength < (long)image.Stride * image.Height)
        {
            ShowMessage("This file can't be previewed.");
            return;
        }

        var bitmap = ImageCache.ToBitmap(new PixelImage(image.Width, image.Height, WithoutPadding(image)));
        Set(
            new Image
            {
                Source = bitmap,
                Margin = new Thickness(12),
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
            },
            $"{image.OriginalWidth} x {image.OriginalHeight}");
        _bitmap = bitmap;
        _isScaledDown = image.Width < image.OriginalWidth;
    }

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

        for (var y = 0; y <= rows; y++)
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var y = 0; y < rows; y++)
        {
            for (var x = 0; x < Math.Min(columns, table.Rows[y].Count); x++)
                Add(table.Rows[y][x], x, y + 1, FontWeight.Normal);
        }

        var isShortened = table.IsShortened || columns < table.Columns.Count || rows < table.Rows.Count;
        Set(
            new ScrollViewer { Content = grid, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto },
            isShortened ? "Only a part of the table is shown." : null);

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
        foreach (var (name, value) in properties.Items)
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

    /// <summary>Loads a scaled image again when there is clearly more space for it.</summary>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_isScaledDown && _request is { } request
            && (e.NewSize.Width * request.Scaling > request.Width * 1.2 || e.NewSize.Height * request.Scaling > request.Height * 1.2))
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
