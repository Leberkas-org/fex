using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Fex.App.Appearance;
using Fex.App.Claude;
using Fex.App.Files;
using Fex.App.Navigation;
using Fex.App.Windows;
using Fex.Core.Claude;

namespace Fex.App.Tabs;

/// <summary>The tabs in the title bar. Dragging is handed over to a <see cref="TabDrag"/>.</summary>
public sealed class TabStrip : Panel
{
    public const double StripHeight = 40;
    private const double MaxTabWidth = 240, MinTabWidth = 60, NewTabWidth = 40;

    private readonly WindowManager _windows;
    private readonly ImageCache _images;
    private readonly TabCollection _tabs;
    private readonly Button _newTab;
    private readonly Border _marker;
    private TabDrag? _drag;
    private int? _markerIndex;

    /// <param name="claudeState">Of the sessions that belong to a tab, or null.</param>
    public TabStrip(
        WindowManager windows, ImageCache images, TabCollection tabs, Action newTab, Action<TabViewModel> close, Func<TabViewModel, ClaudeState?> claudeState)
    {
        _windows = windows;
        _images = images;
        _tabs = tabs;
        CloseTab = close;
        ClaudeStateOf = claudeState;
        Height = StripHeight;
        AutomationProperties.SetName(this, "Tabs");
        AutomationProperties.SetControlTypeOverride(this, Avalonia.Automation.Peers.AutomationControlType.Tab);

        // Panels and borders are hidden from screen readers otherwise.
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Content);

        _newTab = Ui.IconButton("\uE710", "New tab (Ctrl+T)", newTab, 32);
        _marker = new Border { Width = 3, CornerRadius = new CornerRadius(1.5), IsVisible = false, IsHitTestVisible = false }
            .Themed(Border.BackgroundProperty, "Accent");
        tabs.Changed += Rebuild;
        tabs.ActiveChanged += ShowActive;
        Rebuild();
    }

    internal Action<TabViewModel> CloseTab { get; }

    internal Func<TabViewModel, ClaudeState?> ClaudeStateOf { get; }

    /// <summary>The sessions of Claude Code have changed.</summary>
    public void UpdateMarks()
    {
        foreach (var view in Children.OfType<TabItemView>())
            view.Update();
    }

    internal IEnumerable<TabItemView> Items => Children.OfType<TabItemView>().OrderBy(v => _tabs.IndexOf(v.Tab));

    internal double TabWidth { get; private set; } = MaxTabWidth;

    /// <summary>Position at which a dragged tab from another window would be inserted.</summary>
    public int? MarkerIndex
    {
        get => _markerIndex;
        set
        {
            if (_markerIndex == value)
                return;
            _markerIndex = value;
            _marker.IsVisible = value is not null;
            InvalidateArrange();
        }
    }

    /// <summary>The insertion position for a point on this control.</summary>
    public int InsertionIndex(double x) =>
        Math.Clamp((int)Math.Round((x - 8) / TabWidth), 0, _tabs.All.Count);

    /// <summary>The position a dragged tab of this window should take.</summary>
    public int IndexAt(double x) => Math.Clamp((int)((x - 8) / TabWidth), 0, _tabs.All.Count - 1);

    private void Rebuild()
    {
        // Existing views are kept: one of them may be the source of a running drag.
        foreach (var gone in Children.OfType<TabItemView>().Where(v => _tabs.IndexOf(v.Tab) < 0).ToList())
        {
            gone.Detach();
            Children.Remove(gone);
        }

        foreach (var tab in _tabs.All.Where(t => Children.OfType<TabItemView>().All(v => v.Tab != t)).ToList())
            Children.Add(new TabItemView(_images, this, tab));

        if (!Children.Contains(_newTab))
            Children.AddRange([_newTab, _marker]);
        ShowActive();
        InvalidateMeasure();
        InvalidateArrange();
    }

    private void ShowActive()
    {
        foreach (var view in Children.OfType<TabItemView>())
            view.IsActive = view.Tab == _tabs.Active;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 1000 : availableSize.Width;
        TabWidth = Math.Clamp((width - NewTabWidth - 16) / Math.Max(1, _tabs.All.Count), MinTabWidth, MaxTabWidth);
        foreach (var child in Children)
            child.Measure(new Size(child is TabItemView ? TabWidth : NewTabWidth, StripHeight));
        return new Size(Math.Min(width, 8 + TabWidth * _tabs.All.Count + NewTabWidth), StripHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var x = 8.0;
        foreach (var view in Items)
        {
            view.Arrange(new Rect(x, 6, TabWidth, StripHeight - 6));
            x += TabWidth;
        }

        _newTab.Arrange(new Rect(x + 4, 4, 32, 32));
        _marker.Arrange(new Rect(8 + (_markerIndex ?? 0) * TabWidth - 1.5, 8, 3, StripHeight - 12));
        return finalSize;
    }

    // Dragging. The pointer stays captured by the strip, because the dragged tab may leave the window.

    internal void OnTabPressed(TabItemView view, PointerPressedEventArgs e)
    {
        _tabs.Activate(view.Tab);
        if (TopLevel.GetTopLevel(this) is not Windows.ExplorerWindow window)
            return;
        window.CloseSettings();
        _drag = new TabDrag(_windows, window, view.Tab, ScreenPosition(e), e.GetPosition(view));
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _drag?.Move(ScreenPosition(e));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var drag = _drag;
        _drag = null;
        e.Pointer.Capture(null);
        drag?.Drop();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        CancelDrag();
    }

    /// <summary>Returns false if nothing is being dragged.</summary>
    public bool CancelDrag()
    {
        var drag = _drag;
        _drag = null;
        drag?.Cancel();
        return drag is not null;
    }

    private PixelPoint ScreenPosition(PointerEventArgs e) =>
        _windows.PointerPosition?.Invoke() ?? this.PointToScreen(e.GetPosition(this));
}

/// <summary>One tab with icon, title and close button.</summary>
internal sealed class TabItemView : Border
{
    private readonly ImageCache _images;
    private readonly TabStrip _strip;
    private readonly ContentControl _icon = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _title;
    private readonly ClaudeMark _mark = new() { Margin = new Thickness(2, 0) };
    private bool _isActive;
    private bool _hasOpened;

    public TabItemView(ImageCache images, TabStrip strip, TabViewModel tab)
    {
        _images = images;
        _strip = strip;
        Tab = tab;
        CornerRadius = new CornerRadius(8, 8, 0, 0);
        Padding = new Thickness(10, 0, 4, 0);
        Background = Brushes.Transparent;

        _title = new TextBlock
        {
            FontSize = 12,
            Margin = new Thickness(8, 0, 4, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var close = Ui.IconButton("\uE711", "Close tab (Ctrl+W)", () => _strip.CloseTab(Tab), 26);
        close.Height = 24;
        ((TextBlock)close.Content!).FontSize = 10;
        DockPanel.SetDock(_icon, Dock.Left);
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(_mark, Dock.Right);
        Child = new DockPanel { Children = { _icon, close, _mark, _title } };

        AutomationProperties.SetControlTypeOverride(this, Avalonia.Automation.Peers.AutomationControlType.TabItem);
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Content);
        DragDrop.SetAllowDrop(this, true);
        tab.StateChanged += Update;
        Update();
    }

    public TabViewModel Tab { get; }

    public bool IsActive
    {
        set
        {
            _isActive = value;
            AutomationProperties.SetItemStatus(this, value ? "Active" : "");
            ShowBackground(hover: false);
        }
    }

    internal ClaudeState? Mark => _mark.State;

    public void Detach() => Tab.StateChanged -= Update;

    internal void Update()
    {
        var name = Tab.Location.DisplayName;
        var state = _strip.ClaudeStateOf(Tab);
        if (_title.Text == name && _hasOpened == Tab.HasOpened && _mark.State == state)
            return;
        _mark.State = state;
        _title.Text = name;
        _hasOpened = Tab.HasOpened;
        _icon.Content = new ItemIcon(_images, AddressBar.IconItem(Tab.Location, _hasOpened));
        var claude = state is { } shown ? $"Claude: {ClaudeMark.NameOf(shown)}" : null;
        ToolTip.SetTip(this, claude is null ? Tab.Location.Address : $"{Tab.Location.Address}\n{claude}");
        AutomationProperties.SetName(this, claude is null ? name : $"{name}, {claude}");
    }

    private void ShowBackground(bool hover)
    {
        if (_isActive)
            this.Themed(BackgroundProperty, "Bar");
        else if (hover)
            this.Themed(BackgroundProperty, "Hover");
        else
            Background = Brushes.Transparent;
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        ShowBackground(hover: true);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ShowBackground(hover: false);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Handled)
            return;
        var properties = e.GetCurrentPoint(this).Properties;
        if (properties.IsLeftButtonPressed)
            _strip.OnTabPressed(this, e);
        else if (properties.IsMiddleButtonPressed)
            _strip.CloseTab(Tab);
        e.Handled = true;
    }
}
