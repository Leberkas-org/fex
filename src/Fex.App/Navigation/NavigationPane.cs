using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Fex.App.Appearance;
using Fex.App.Files;
using Fex.App.Tabs;
using Fex.Core.Files;
using Fex.Core.Navigation;
using Fex.Core.Settings;

namespace Fex.App.Navigation;

/// <summary>One row of the tree. The tree is kept as a flat list, so that the stock list box can virtualize it.</summary>
public sealed class NavigationNode(string title, Location location, int depth, NavigationNode? parent) : INotifyPropertyChanged
{
    private bool _isExpanded;
    private bool _canExpand = true;

    public string Title { get; } = title;
    public Location Location { get; } = location;
    public int Depth { get; } = depth;
    public NavigationNode? Parent { get; } = parent;
    /// <summary>Pinned to Quick access, and not one of the folders it starts with.</summary>
    public bool IsPinnedByUser { get; init; }

    public FolderItem Icon { get; init; } = AddressBar.IconItem(location);

    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value, nameof(IsExpanded));
    }

    /// <summary>Assumed until the folder has been read once.</summary>
    public bool CanExpand
    {
        get => _canExpand;
        set => Set(ref _canExpand, value, nameof(CanExpand));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set(ref bool field, bool value, string name)
    {
        if (field == value)
            return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

/// <summary>Quick access and the folder tree under This PC.</summary>
public sealed class NavigationPane : ListBox
{
    private readonly NavigationFeature _navigation;
    private readonly FilesFeature _files;
    private readonly SettingsStore _settings;
    private readonly Action<Action> _post;
    private readonly ObservableCollection<NavigationNode> _nodes = [];
    private readonly NavigationNode _quickAccess = new("Quick access", Location.QuickAccess, 0, null);
    private readonly NavigationNode _thisPc = new("This PC", Location.ThisPc, 0, null);
    private readonly Avalonia.Threading.DispatcherTimer _driveTimer;
    private readonly Border _dropLine = new Border
    {
        Height = 2,
        VerticalAlignment = VerticalAlignment.Top,
        IsHitTestVisible = false,
        IsVisible = false,
    }.Themed(Border.BackgroundProperty, "Accent");
    private TabViewModel? _tab;
    private string _drives = "";

    public NavigationPane(NavigationFeature navigation, FilesFeature files, SettingsStore settings, Action<Action> post)
    {
        _navigation = navigation;
        _files = files;
        _settings = settings;
        _post = post;
        Classes.Add("navigation");
        SelectionMode = SelectionMode.Single;
        AutomationProperties.SetName(this, "Navigation pane");
        ItemTemplate = new FuncDataTemplate<NavigationNode>((node, _) => node is null ? null : CreateRow(node));
        ItemsSource = _nodes;
        _nodes.Add(_quickAccess);
        _nodes.Add(_thisPc);

        _driveTimer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _driveTimer.Tick += (_, _) => RefreshDrives();
    }

    protected override Type StyleKeyOverride => typeof(ListBox);

    public event Action<Location>? OpenInNewTabRequested;

    /// <summary>The menu of a folder was asked for, with the pointer if the last argument is true.</summary>
    public event Action<NavigationNode, Control, bool>? MenuRequested;

    public IReadOnlyList<NavigationNode> Nodes => _nodes;

    public TabViewModel? Tab
    {
        get => _tab;
        set
        {
            if (_tab is not null)
                _tab.StateChanged -= MarkCurrent;
            _tab = value;
            if (_tab is not null)
                _tab.StateChanged += MarkCurrent;
            MarkCurrent();
        }
    }

    /// <summary>Where the line for dropping a folder is, from the top of the pane. Null while there is none.</summary>
    internal double? DropLine => _dropLine.IsVisible ? _dropLine.Margin.Top + _dropLine.Height / 2 : null;

    /// <summary>Shows where a folder dropped at the position would be pinned.</summary>
    /// <returns>The index among the pins. Null outside of Quick access.</returns>
    public int? SetDropPosition(Point? position)
    {
        _dropLine.IsVisible = false;
        if (position is not { } point || !new Rect(Bounds.Size).Contains(point))
            return null;

        var rows = _nodes.TakeWhile(n => n != _thisPc).Select((_, i) => RowBounds(i)).ToList();
        var hit = rows.FindIndex(r => r is { } row && point.Y < row.Bottom);
        if (hit < 0)
            return null;

        // The heading stands for the end of the list, also when the pins are collapsed.
        var row = rows[hit]!.Value;
        var before = hit > 0 && point.Y < row.Center.Y;
        var index = hit == 0 ? _settings.Pins.Count : before ? hit - 1 : hit;
        var target = hit == 0 ? rows[^1] : row;
        if (target is { } shown)
        {
            _dropLine.Margin = new Thickness(shown.X, (before ? shown.Y : shown.Bottom) - _dropLine.Height / 2, shown.X, 0);
            _dropLine.IsVisible = true;
        }

        return index;
    }

    /// <summary>Null for rows that are scrolled out of view.</summary>
    private Rect? RowBounds(int index) =>
        ContainerFromIndex(index) is { } row && row.TranslatePoint(default, this) is { } corner
            ? new Rect(corner, row.Bounds.Size)
            : null;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        AdornerLayer.SetAdornedElement(_dropLine, this);
        AdornerLayer.SetIsClipEnabled(_dropLine, true);
        AdornerLayer.GetAdornerLayer(this)?.Children.Add(_dropLine);
        _settings.PinsChanged += OnPinsChanged;
        _ = Expand(_quickAccess);
        _ = Expand(_thisPc);
        _drives = DriveList();
        _driveTimer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        (_dropLine.Parent as AdornerLayer)?.Children.Remove(_dropLine);
        _settings.PinsChanged -= OnPinsChanged;
        _driveTimer.Stop();
    }

    private Control CreateRow(NavigationNode node)
    {
        var chevron = Ui.Glyph("\uE974", 9);
        var arrow = new Border { Width = 20, Height = 24, Background = Brushes.Transparent, Child = chevron };
        void Show()
        {
            arrow.Opacity = node.CanExpand ? 1 : 0;
            chevron.RenderTransform = node.IsExpanded ? new RotateTransform(90) : null;
        }

        node.PropertyChanged += (_, _) => Show();
        Show();
        arrow.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            _ = Toggle(node);
        };

        Panel row = node.IsPinnedByUser ? new DockPanel() : new StackPanel { Orientation = Orientation.Horizontal };
        row.Margin = new Thickness(node.Depth * 14, 0, 0, 0);
        row.Children.Add(arrow);
        row.Children.Add(new ItemIcon(_files.Images, node.Icon) { Margin = new Thickness(2, 0, 8, 0) });
        var title = new TextBlock { Text = node.Title, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
        if (node.IsPinnedByUser)
        {
            // At the right edge. The name takes what is left.
            var pin = Ui.Glyph("\uE840", 11);
            pin.Margin = new Thickness(6, 0, 12, 0);
            pin.Opacity = 0.7;
            pin.IsHitTestVisible = false;
            DockPanel.SetDock(pin, Dock.Right);
            row.Children.Add(pin);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
        }

        row.Children.Add(title);
        AutomationProperties.SetName(row, node.Title);
        return row;
    }

    protected override void PrepareContainerForItemOverride(Control container, object? item, int index)
    {
        base.PrepareContainerForItemOverride(container, item, index);
        if (item is not NavigationNode node)
            return;
        AutomationProperties.SetName(container, node.Title);
        AutomationProperties.SetHelpText(container, node.IsPinnedByUser ? "Pinned" : "");
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if ((e.Source as StyledElement)?.DataContext is not NavigationNode node)
            return;
        switch (e.InitialPressMouseButton)
        {
            case MouseButton.Left when e.Source is not Border { Width: 20 }:
                _tab?.Navigate(node.Location);
                break;
            case MouseButton.Middle:
                OpenInNewTabRequested?.Invoke(node.Location);
                break;
            case MouseButton.Right:
                MenuRequested?.Invoke(node, (Control)e.Source!, true);
                break;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (!e.Handled && e.Key == Key.Apps)
            e.Handled = RequestMenu();
    }

    private bool RequestMenu()
    {
        if (SelectedItem is not NavigationNode node || ContainerFromItem(node) is not { } row)
            return false;
        MenuRequested?.Invoke(node, row, false);
        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e is { Key: Key.F10, KeyModifiers: KeyModifiers.Shift } && RequestMenu())
        {
            e.Handled = true;
            return;
        }

        if (SelectedItem is NavigationNode node && e.KeyModifiers == KeyModifiers.None)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    _tab?.Navigate(node.Location);
                    e.Handled = true;
                    return;
                case Key.Right when !node.IsExpanded:
                    _ = Expand(node);
                    e.Handled = true;
                    return;
                case Key.Left when node.IsExpanded:
                    Collapse(node);
                    e.Handled = true;
                    return;
                case Key.Left when node.Parent is not null:
                    SelectedItem = node.Parent;
                    e.Handled = true;
                    return;
            }
        }

        base.OnKeyDown(e);
    }

    public Task Toggle(NavigationNode node)
    {
        if (!node.IsExpanded)
            return Expand(node);
        Collapse(node);
        return Task.CompletedTask;
    }

    public async Task Expand(NavigationNode node)
    {
        if (node.IsExpanded)
            return;
        node.IsExpanded = true;

        IReadOnlyList<FolderItem> folders = [];
        try
        {
            folders = await _navigation.Subfolders.Read(node.Location);
        }
        catch (FolderUnavailableException)
        {
            // A denied or missing folder simply has nothing to expand. Opening it explains why.
        }

        // The user may have collapsed it, or it may have disappeared, while it was being read.
        var index = _nodes.IndexOf(node);
        if (!node.IsExpanded || index < 0 || (index + 1 < _nodes.Count && _nodes[index + 1].Parent == node))
            return;

        // Quick access keeps the order in which the folders were pinned.
        if (node == _quickAccess)
            folders = [.. _settings.Pins.Select(p => _navigation.Defaults.ItemFor(p))];

        foreach (var folder in folders)
        {
            var title = Files.ItemText.Name(folder, true, _files.TypeNames.GetTypeName);
            var location = LocationParser.FromPath(folder.Path);
            _nodes.Insert(++index, new NavigationNode(title, location, node.Depth + 1, node)
            {
                IsPinnedByUser = node == _quickAccess && location is FolderLocation pin && !_navigation.Defaults.Contains(pin),
                Icon = folder,
                CanExpand = node != _quickAccess,
            });
        }

        node.CanExpand = folders.Count > 0;
        node.IsExpanded = folders.Count > 0;
        MarkCurrent();
    }

    public void Collapse(NavigationNode node)
    {
        node.IsExpanded = false;
        var index = _nodes.IndexOf(node) + 1;
        while (index < _nodes.Count && _nodes[index].Depth > node.Depth)
            _nodes.RemoveAt(index);
        MarkCurrent();
    }

    private void OnPinsChanged() => _post(() => _ = Reload(_quickAccess));

    private void RefreshDrives()
    {
        var drives = DriveList();
        if (drives == _drives)
            return;
        _drives = drives;
        _ = Reload(_thisPc);
    }

    private Task Reload(NavigationNode node)
    {
        if (!node.IsExpanded && node.CanExpand)
            return Task.CompletedTask;
        Collapse(node);
        node.CanExpand = true;
        return Expand(node);
    }

    private static string DriveList() => string.Join(',', new SystemDrives().List().Select(d => d.Name));

    /// <summary>Highlights the row of the shown location, if there is one.</summary>
    private void MarkCurrent()
    {
        var location = _tab?.Location;
        SelectedItem = _nodes.FirstOrDefault(n => n.Location.Equals(location));
    }
}
