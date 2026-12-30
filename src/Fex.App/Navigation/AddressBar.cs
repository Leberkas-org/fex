using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Fex.App.Appearance;
using Fex.App.Files;
using Fex.App.Tabs;
using Fex.Core.Files;
using Fex.Core.Git;
using Fex.Core.Navigation;

namespace Fex.App.Navigation;

/// <summary>Shows the location as clickable segments, or as text while it is edited.</summary>
public sealed class AddressBar : Border
{
    private readonly FilesFeature _files;
    private readonly SubfolderReader _subfolders;
    private readonly SegmentsPanel _segments = new();
    private readonly TextBox _editor;
    private readonly Border _progress;
    private TabViewModel? _tab;
    private Location? _shown;
    private bool _hasOpened;

    public AddressBar(FilesFeature files, SubfolderReader subfolders)
    {
        _files = files;
        _subfolders = subfolders;
        Height = 32;
        CornerRadius = new CornerRadius(4);
        BorderThickness = new Thickness(1);
        ClipToBounds = true;
        this.Themed(BackgroundProperty, "Input").Themed(BorderBrushProperty, "Line");

        _editor = new TextBox { IsVisible = false, VerticalContentAlignment = VerticalAlignment.Center };
        _editor.Classes.Add("plain");
        AutomationProperties.SetName(_editor, "Address");
        _editor.KeyDown += OnEditorKeyDown;
        _editor.LostFocus += (_, _) => EndEdit();

        _progress = new Border { Height = 2, VerticalAlignment = VerticalAlignment.Bottom, IsVisible = false }
            .Themed(BackgroundProperty, "Accent");
        Child = new Panel { Children = { _segments, _editor, _progress } };
    }

    /// <summary>Raised when editing ends, so that the file list can take the focus back.</summary>
    public event Action? Finished;

    public TabViewModel? Tab
    {
        get => _tab;
        set
        {
            if (_tab is not null)
                _tab.StateChanged -= Update;
            _tab = value;
            if (_tab is not null)
                _tab.StateChanged += Update;
            EndEdit();
            Update();
        }
    }

    /// <summary>The user has entered the address of a repository instead of a folder.</summary>
    public event Action<GitAddress>? RepositoryEntered;

    internal TextBox Editor => _editor;

    internal SegmentsPanel Segments => _segments;

    public void BeginEdit()
    {
        if (_tab is null)
            return;
        _editor.Text = _tab.Location.Address;
        _editor.IsVisible = true;
        _segments.IsVisible = false;
        _editor.Focus();
        _editor.SelectAll();
    }

    private void EndEdit()
    {
        _editor.IsVisible = false;
        _segments.IsVisible = true;
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            EndEdit();
            Finished?.Invoke();
        }
        else if (e.Key == Key.Enter)
        {
            if (GitAddress.TryParse(_editor.Text, out var address))
                RepositoryEntered?.Invoke(address);
            else if (LocationParser.TryParse(_editor.Text, out var location, out var error))
                _tab?.Navigate(location);
            else
                _tab?.ShowError(error);
            EndEdit();
            Finished?.Invoke();
        }
        else
        {
            return;
        }

        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        // Reached only beside the segments, which handle their own clicks.
        if (!e.Handled && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginEdit();
            e.Handled = true;
        }
    }

    private void Update()
    {
        // Quick loads should not make the bar flicker.
        _progress.IsVisible = _tab?.Pending is not null;
        var location = _tab?.Pending ?? _tab?.Location;
        var hasOpened = _tab?.HasOpened == true;
        if (location is null || location.Equals(_shown) && hasOpened == _hasOpened)
            return;
        (_shown, _hasOpened) = (location, hasOpened);

        _segments.Children.Clear();
        _segments.Children.Add(new ItemIcon(_files.Images, IconItem(location, hasOpened)) { Margin = new Thickness(10, 0, 4, 0) });
        foreach (var segment in location.Segments())
        {
            var button = Ui.FlatButton(new TextBlock { Text = segment.DisplayName }, () => _tab?.Navigate(segment));
            button.Padding = new Thickness(6, 0);
            button.Height = 26;
            AutomationProperties.SetName(button, segment.DisplayName);
            _segments.Children.Add(button);

            if (segment is QuickAccessLocation)
                continue;
            var arrow = Ui.IconButton("\uE974", $"Folders in {segment.DisplayName}", width: 20);
            arrow.Height = 26;
            ((TextBlock)arrow.Content!).FontSize = 9;
            arrow.Click += (_, _) => _ = ShowSubfolders(arrow, segment);
            _segments.Children.Add(arrow);
        }
    }

    /// <param name="mayTouch">
    /// False to use the usual icon of folders. Asking for the real one can wake a disk or wait for a network share.
    /// </param>
    internal static FolderItem IconItem(Location location, bool mayTouch = true) => location switch
    {
        FolderLocation when !mayTouch => new FolderItem("", Environment.SystemDirectory, FileAttributes.Directory, 0, DateTime.UnixEpoch),
        FolderLocation folder => FolderItem.ForFolder(folder),
        // Windows' own icons for these pages, by the identifiers of the matching shell folders.
        ThisPcLocation => new FolderItem("This PC", "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", FileAttributes.Directory, 0, default),
        _ => new FolderItem("Quick access", "::{F874310E-B6B7-47DC-BC84-B9E6B38F5903}", FileAttributes.Directory, 0, default),
    };

    private async Task ShowSubfolders(Button arrow, Location segment)
    {
        IReadOnlyList<FolderItem> folders;
        try
        {
            folders = await _subfolders.Read(segment);
        }
        catch (FolderUnavailableException e)
        {
            _tab?.ShowError(e.Message);
            return;
        }

        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        foreach (var folder in folders)
        {
            var item = new MenuItem
            {
                Header = new TextBlock { Text = ItemText(folder) },
                Icon = new ItemIcon(_files.Images, folder),
            };
            item.Click += (_, _) => _tab?.Navigate(LocationParser.FromPath(folder.Path));
            menu.Items.Add(item);
        }

        if (folders.Count == 0)
            menu.Items.Add(new MenuItem { Header = "No subfolders", IsEnabled = false });
        menu.ShowAt(arrow);
    }

    private string ItemText(FolderItem folder) => Files.ItemText.Name(folder, true, _files.TypeNames.GetTypeName);

    /// <summary>Lays out segments from left to right. If there is not enough room, the outermost ones are left out.</summary>
    internal sealed class SegmentsPanel : Panel
    {
        private int _first;

        protected override Size MeasureOverride(Size availableSize)
        {
            foreach (var child in Children)
                child.Measure(new Size(double.PositiveInfinity, availableSize.Height));

            // The first child is the icon and always stays; each segment is a name and an arrow.
            var icon = Children.Count > 0 ? Children[0].DesiredSize.Width : 0;
            var width = icon + Children.Skip(1).Sum(c => c.DesiredSize.Width);
            _first = 1;
            while (width > availableSize.Width - 40 && _first < Children.Count - 2)
            {
                width -= Children[_first].DesiredSize.Width + Children[_first + 1].DesiredSize.Width;
                _first += 2;
            }

            return new Size(Math.Min(width, availableSize.Width), Children.Select(c => c.DesiredSize.Height).DefaultIfEmpty().Max());
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var x = 0.0;
            for (var i = 0; i < Children.Count; i++)
            {
                var child = Children[i];
                var isShown = i == 0 || i >= _first;
                var width = isShown ? child.DesiredSize.Width : 0;
                child.Arrange(new Rect(x, 0, Math.Min(width, Math.Max(0, finalSize.Width - x)), finalSize.Height));
                x += width;
            }

            return finalSize;
        }
    }
}
