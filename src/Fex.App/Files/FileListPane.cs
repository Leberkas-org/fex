using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Fex.App.Appearance;
using Fex.App.Tabs;
using Fex.Core.Settings;

namespace Fex.App.Files;

/// <summary>The file list with its column headers and scroll bars.</summary>
public sealed class FileListPane : Grid
{
    private readonly ScrollBar _vertical = new() { Orientation = Orientation.Vertical, AllowAutoHide = true };
    private readonly ScrollBar _horizontal = new() { Orientation = Orientation.Horizontal, AllowAutoHide = true };
    private readonly TextBlock _reason = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    private readonly Border _unreachable;
    private TabViewModel? _tab;
    private bool _updating;

    public FileListPane(FileListView list)
    {
        List = list;
        Header = new DetailsHeader(list.FitColumn);
        RowDefinitions = new RowDefinitions("Auto,*,Auto");
        ColumnDefinitions = new ColumnDefinitions("*,Auto");

        SetRow(Header, 0);
        SetColumnSpan(Header, 2);
        SetRow(list, 1);
        SetRow(_vertical, 1);
        SetColumn(_vertical, 1);
        SetRow(_horizontal, 2);
        Retry = new Button { Content = "Try again", HorizontalAlignment = HorizontalAlignment.Center };
        Retry.Click += (_, _) =>
        {
            // The button goes away while loading, and shortcuts need something that has the focus.
            list.Focus();
            _tab?.Refresh();
        };
        AutomationProperties.SetLiveSetting(_reason, AutomationLiveSetting.Assertive);
        _unreachable = new Border
        {
            IsVisible = false,
            Child = new StackPanel
            {
                MaxWidth = 480,
                Spacing = 16,
                Margin = new Thickness(24),
                VerticalAlignment = VerticalAlignment.Center,
                Children = { _reason, Retry },
            },
        }.Themed(Border.BackgroundProperty, "Content");
        SetRowSpan(_unreachable, 3);
        SetColumnSpan(_unreachable, 2);
        Children.AddRange([Header, list, _vertical, _horizontal, _unreachable]);

        list.ScrollChanged += UpdateBars;
        _vertical.ValueChanged += (_, _) => OnBarMoved();
        _horizontal.ValueChanged += (_, _) => OnBarMoved();
    }

    public FileListView List { get; }

    public DetailsHeader Header { get; }

    /// <summary>Shown instead of the list if a restored tab cannot open its folder.</summary>
    internal Button Retry { get; }

    internal string? UnreachableText => _unreachable.IsVisible ? _reason.Text : null;

    public TabViewModel? Tab
    {
        get => _tab;
        set
        {
            if (_tab is not null)
            {
                _tab.ViewChanged -= UpdateHeader;
                _tab.StateChanged -= UpdateUnreachable;
            }

            _tab = value;
            if (_tab is not null)
            {
                _tab.ViewChanged += UpdateHeader;
                _tab.StateChanged += UpdateUnreachable;
            }

            Header.Tab = value;
            List.Tab = value;
            UpdateHeader();
            UpdateUnreachable();
        }
    }

    private void UpdateHeader() => Header.IsVisible = _tab?.View.Mode == FolderViewMode.Details;

    private void UpdateUnreachable()
    {
        _reason.Text = _tab?.Unreachable;
        _unreachable.IsVisible = _reason.Text is not null;
    }

    private void UpdateBars()
    {
        var (layout, offset, size) = (List.Layout, List.Offset, List.Bounds.Size);
        _updating = true;
        Update(_vertical, layout.ScrollsHorizontally ? 0 : layout.Extent.Height, size.Height, offset.Y, layout.ScrollStep);
        Update(_horizontal, layout.Extent.Width, size.Width, offset.X, 48);
        _updating = false;
        Header.SideOffset = offset.X;
    }

    private static void Update(ScrollBar bar, double extent, double size, double offset, double step)
    {
        bar.IsVisible = extent > size + 0.5;
        bar.Maximum = Math.Max(0, extent - size);
        bar.ViewportSize = size;
        bar.LargeChange = Math.Max(1, size - step);
        bar.SmallChange = step;
        bar.Value = offset;
    }

    private void OnBarMoved()
    {
        if (!_updating)
            List.Offset = new Vector(_horizontal.Value, _vertical.Value);
    }
}
