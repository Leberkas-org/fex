using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Fex.App.Appearance;
using Fex.App.Files;
using Fex.App.Git;
using Fex.App.Windows;
using Fex.Core.Files;
using Fex.Core.Settings;
using Fex.Core.StatusBar;

namespace Fex.App.StatusBar;

/// <summary>The status bar of a window: segments, or plain text with Powerline off.</summary>
public sealed class WindowStatusBar : Border
{
    private readonly ExplorerWindow _window;
    private readonly SettingsStore _settings;
    private readonly Activities _activities;
    private readonly FreeSpace _space;
    private readonly TextBlock _plain = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0) };
    private readonly SegmentPanel _segments = new();

    /// <summary>Only for screen readers. They announce changes of a text that stays, but not of a segment that appears.</summary>
    private readonly TextBlock _announced = new() { Opacity = 0, IsHitTestVisible = false };

    private Flyout? _listFlyout;

    public WindowStatusBar(ExplorerWindow window, SettingsStore settings, Activities activities, FreeSpace space)
    {
        _window = window;
        _settings = settings;
        _activities = activities;
        _space = space;
        Height = SegmentButton.BarHeight + 1;
        BorderThickness = new Thickness(0, 1, 0, 0);
        this.Themed(BackgroundProperty, "Bar").Themed(BorderBrushProperty, "Line");
        AutomationProperties.SetName(_segments, "Status bar");
        AutomationProperties.SetLiveSetting(_plain, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(_announced, AutomationLiveSetting.Polite);
        Child = new Panel { Children = { _announced, _plain, _segments } };
        foreach (var segment in _segments.Segments)
            segment.Click += (_, _) => OnClick(segment);
        activities.Changed += Update;
        space.Changed += Update;
        Palette.Current.Changed += Update;
    }

    internal SegmentPanel Segments => _segments;

    internal string? PlainText => _plain.Text;

    internal TextBlock Announced => _announced;

    /// <summary>The open list of running commands.</summary>
    internal ActivityList? List { get; private set; }

    /// <summary>The open menu with Fetch, Pull and Push.</summary>
    internal MenuFlyout? RemoteMenu { get; private set; }

    public void Update()
    {
        if (_window.Tabs.Active is not { } tab)
            return;
        var options = _settings.Current.StatusBar;

        // A tab that has not opened its folder yet must not touch the drive.
        _space.Follow(options.NeedsFreeSpace && tab.HasOpened ? tab.Location : null);
        var selected = tab.Selection.Selected;
        _plain.Text = PlainTextOf(tab.Items.Count, selected, tab.Pending);
        _plain.IsVisible = !options.IsPowerline;
        _segments.IsVisible = _announced.IsVisible = options.IsPowerline;

        var space = _space.Current;
        var segments = Core.StatusBar.Segments.Of(
            new StatusBarState(
                tab.Items.Count, selected.Count, SizeOf(selected), tab.Pending?.DisplayName, _window.Repository.State, _activities.Running,
                space is null ? null : ItemText.Size(space.Free), space is null ? null : ItemText.Size(space.Total), _space.Root?.TrimEnd('\\'),
                _window.Claude.CountsOf(tab)),
            options).ToDictionary(s => s.Kind);
        var look = Palette.Current.IsContrast ? SegmentLook.Boxes : options.Style == StatusBarStyle.Subtle ? SegmentLook.Plain : SegmentLook.Arrows;
        foreach (var button in _segments.Segments)
        {
            button.Look = look;
            button.Segment = segments.GetValueOrDefault(button.Kind);
            button.InvalidateVisual();
        }

        // Without the progress, which would never let the user hear anything else.
        _announced.Text = string.Join(", ", _segments.Segments.Where(s => s.IsLeft && s.Segment is not null).Select(s => s.Segment!.Name));
        List?.Show(_activities.Running);
        if (_activities.Running.Count == 0)
            _listFlyout?.Hide();
    }

    internal static string PlainTextOf(int count, IReadOnlyList<FolderItem> selected, Location? pending)
    {
        var text = count == 1 ? "1 item" : $"{count:N0} items";
        if (selected.Count > 0)
        {
            text += selected.Count == 1 ? "     1 item selected" : $"     {selected.Count:N0} items selected";
            if (SizeOf(selected) is { } size)
                text += $"  {size}";
        }

        return pending is null ? text : $"Opening {pending.DisplayName}...     {text}";
    }

    private static string? SizeOf(IReadOnlyList<FolderItem> selected) =>
        selected.Count > 0 && selected.All(i => !i.IsFolder) ? ItemText.Size(selected.Sum(i => i.Size)) : null;

    private void OnClick(SegmentButton segment)
    {
        switch (segment.Kind)
        {
            case SegmentKind.Items:
                _window.Tabs.Active?.Selection.SelectAll();
                _window.FocusList();
                break;
            case SegmentKind.Selection:
                _window.Tabs.Active?.Selection.Clear();
                _window.FocusList();
                break;
            case SegmentKind.Conflicts or SegmentKind.Operation or SegmentKind.Changes:
                _window.ShowChanges();
                break;
            case SegmentKind.Sessions:
                _window.Claude.ShowList(segment, PlacementMode.TopEdgeAlignedRight);
                break;
            case SegmentKind.Progress:
                ShowList(segment);
                break;
            case SegmentKind.Sync:
                ShowRemoteMenu(segment);
                break;
            case SegmentKind.Branch:
                _window.CommandBar.ShowBranchMenu(segment, PlacementMode.TopEdgeAlignedRight);
                break;
        }
    }

    private void ShowRemoteMenu(Control at)
    {
        var git = _window.Git;
        var menu = new MenuFlyout { Placement = PlacementMode.TopEdgeAlignedRight };
        Add("Fetch", git.CanFetch, git.Fetch);
        Add("Pull", git.CanPull, git.Pull);
        Add("Push", git.CanPush, git.Push);
        menu.Closed += (_, _) => RemoteMenu = null;
        RemoteMenu = menu;
        menu.ShowAt(at);

        void Add(string text, bool isEnabled, Func<Task> run)
        {
            var item = new MenuItem { Header = text, IsEnabled = isEnabled };
            item.Click += (_, _) => _ = run();
            menu.Items.Add(item);
        }
    }

    private void ShowList(Control at)
    {
        var list = new ActivityList { Width = 420 };
        list.Show(_activities.Running);
        var flyout = new Flyout { Placement = PlacementMode.TopEdgeAlignedRight, Content = list };
        flyout.Closed += (_, _) => (List, _listFlyout) = (null, null);
        (List, _listFlyout) = (list, flyout);
        flyout.ShowAt(at);
    }

    /// <summary>Files in the open folder have changed.</summary>
    public void OnFilesChanged() => _space.Touch();

    public void Close()
    {
        _activities.Changed -= Update;
        Palette.Current.Changed -= Update;
        _space.Dispose();
    }
}
