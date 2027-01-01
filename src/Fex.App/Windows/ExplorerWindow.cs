using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fex.App.Appearance;
using Fex.App.Claude;
using Fex.App.Files;
using Fex.App.Git;
using Fex.App.Navigation;
using Fex.App.Previews;
using Fex.App.Programs;
using Fex.App.Settings;
using Fex.App.Solutions;
using Fex.App.StatusBar;
using Fex.App.Tabs;
using Fex.App.Updates;
using Fex.Core.Files;
using Fex.Core.Git;
using Fex.Core.Navigation;
using Fex.Core.Previews;
using Fex.Core.Sessions;
using Fex.Core.Settings;
using Fex.Core.StatusBar;
using Fex.Previews;

namespace Fex.App.Windows;

/// <summary>One window: tabs in the title bar, address row, command bar, panes and status bar.</summary>
public sealed class ExplorerWindow : Window
{
    private static readonly FolderViewMode[] Zoom =
    [
        FolderViewMode.Tiles, FolderViewMode.Details, FolderViewMode.List, FolderViewMode.SmallIcons,
        FolderViewMode.MediumIcons, FolderViewMode.LargeIcons, FolderViewMode.ExtraLargeIcons,
    ];

    private readonly FilesFeature _filesFeature;
    private readonly ProgramsFeature _programs;
    private readonly SettingsFeature _settingsFeature;
    private readonly SettingsStore _settings;
    private readonly TabOpener _opener;
    private readonly AppUpdates _updates;
    private readonly WindowManager _windows;
    private readonly Action<Action> _post;
    private readonly FileListPane _files;
    private readonly AddressBar _address;
    private readonly NavigationPane _navigation;
    private readonly FileCommandBar _commands;
    private readonly TextBox _filter;
    private readonly WindowStatusBar _statusBar;
    private readonly Activities _activities;
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _errorBar;
    private readonly ActivityBar _activity;
    private readonly Panel _side;
    private readonly Button _back, _forward, _up, _refresh;
    private readonly Grid _body;
    private readonly Control _titleBar;
    private readonly Button _maximize;
    private readonly Panel _content = new();
    private TabViewModel? _shown;
    private TabItemView? _dropTab;
    private long _dropTabSince;
    private (IDataTransfer Data, IReadOnlyList<FolderLocation> Folders)? _draggedFolders;
    private WindowState _beforeFullScreen;
    private bool _placementChanging;

    /// <param name="post">Runs an action on the UI thread.</param>
    public ExplorerWindow(
        FilesFeature files, NavigationFeature navigation, TabOpener opener, GitFeature git, PreviewService previews, ProgramsFeature programs,
        SettingsFeature settingsFeature, StatusBarFeature status, SolutionFeature solutions, ClaudeFeature claude, AppUpdates updates, WindowManager windows, Action<Action> post)
    {
        _filesFeature = files;
        _programs = programs;
        _settingsFeature = settingsFeature;
        _settings = settingsFeature.Store;
        _opener = opener;
        _updates = updates;
        _windows = windows;
        _post = post;
        var settings = _settings.Current;
        Title = "fex";
        Width = settings.WindowWidth;
        Height = settings.WindowHeight;
        MinWidth = 480;
        MinHeight = 320;
        if (settings.IsMaximized)
            WindowState = WindowState.Maximized;
        Placement = new WindowPlacement(0, 0, Width, Height, settings.IsMaximized);
        PositionChanged += (_, _) => UpdatePlacement();
        SizeChanged += (_, _) => UpdatePlacement();
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaTitleBarHeightHint = TabStrip.StripHeight;
        WindowDecorations = WindowDecorations.BorderOnly;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 13;
        this.Themed(BackgroundProperty, "Window").Themed(ForegroundProperty, "Text");

        Tabs = new TabCollection();
        Claude = new WindowSessions(claude, programs, opener, this, post);
        Strip = new TabStrip(windows, files.Images, Tabs, () => Execute(AppCommand.NewTab), CloseTab, Claude.StateOf);
        _files = new FileListPane(new FileListView(files.Images, _settings, files.TypeNames));
        Files = new FileCommands(files, programs, _settings, opener, this, List);
        _address = new AddressBar(files, navigation.Subfolders);
        _address.Finished += FocusList;
        _navigation = new NavigationPane(navigation, files, _settings, post);
        Repository = new RepositoryModel(git.Repositories, _settings, post);
        Git = new RepositoryCommands(git, _settings, programs.Launcher, this, Repository);
        _address.RepositoryEntered += address => _ = Git.Use(address);
        _commands = new FileCommandBar(this, _settings, files.Images, programs.Search, updates);
        _activities = new Activities(Repository, git.Clones);
        _activity = new ActivityBar(_activities) { IsElsewhere = settings.StatusBar.TakesProgress };
        _statusBar = new WindowStatusBar(this, _settings, _activities, new FreeSpace(status.ReadSpace, status.Time, post));
        Preview = new PreviewPane(previews, post, path => programs.Search.Console?.RunnerOf(path));
        Preview.LinkActivated += (document, address) => _ = FollowLink(document, address);
        Preview.RunRequested += path => _ = Files.RunScript(path);
        RepositoryPane = new RepositoryPane(Repository, Git, _settings, git.Portraits);
        RepositoryPane.Changes.OpenRequested += Reveal;
        Solutions = new SolutionModel(solutions.Threads, post);
        Pane = new FolderPane(Solutions, Repository, RepositoryPane, _settings) { IsVisible = false };
        Pane.ViewChanged += UpdateSelection;
        Pane.Solution.ProjectChosen += folder => _shown?.Navigate(folder);
        _side = new Panel { Children = { Preview, Pane } };

        _back = Ui.IconButton("\uE72B", "Back (Alt+Left)", () => Execute(AppCommand.Back));
        _forward = Ui.IconButton("\uE72A", "Forward (Alt+Right)", () => Execute(AppCommand.Forward));
        _up = Ui.IconButton("\uE74A", "Up (Alt+Up)", () => Execute(AppCommand.Up));
        _refresh = Ui.IconButton("\uE72C", "Refresh (F5)", OnRefreshClicked);
        _filter = CreateFilter();
        _errorBar = CreateErrorBar();
        _maximize = CaptionButton("\uE922", "Maximize", WindowDecorationsElementRole.MaximizeButton, ToggleMaximized);
        _titleBar = CreateTitleBar();
        _body = CreateBody(settings);
        Content = CreateLayout();

        Tabs.ActiveChanged += ShowActiveTab;
        Tabs.ActiveChanged += CloseSettings;
        Tabs.Changed += UpdateTitle;
        Tabs.Changed += CloseSettings;
        _settings.Changed += OnSettingsChanged;
        Repository.Changed += UpdateSelection;
        Tabs.Changed += Claude.ForgetTabs;
        Claude.Changed += UpdateSessions;
        programs.Search.Changed += UpdatePrograms;
        updates.Changed += _commands.UpdateRestart;
        ConnectList();

        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnPreviewPointerPressed, RoutingStrategies.Tunnel);
        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragOverHandler(this, OnDragOver);
        DragDrop.AddDragLeaveHandler(this, (_, _) => EndDrop());
        DragDrop.AddDropHandler(this, OnDrop);
        // The search must not compete with the start, and the first activation comes before the window is shown.
        var isOpened = false;
        Opened += (_, _) =>
        {
            FocusList();
            isOpened = true;
            programs.Search.Start();
        };
        Activated += (_, _) =>
        {
            ShowCutItems();
            if (isOpened)
                programs.Search.Start();
        };
        UpdatePreviewVisibility();
    }

    public TabCollection Tabs { get; }

    public TabStrip Strip { get; }

    public FileCommands Files { get; }

    internal FileListView List => _files.List;

    internal FileListPane FilePane => _files;

    internal AddressBar Address => _address;

    internal NavigationPane Navigation => _navigation;

    internal TextBox FilterBox => _filter;

    internal string? Status => _statusBar.PlainText;

    internal WindowStatusBar StatusBar => _statusBar;

    internal string? ErrorText => _errorBar.IsVisible ? _error.Text : null;

    internal PreviewPane Preview { get; }

    internal RepositoryModel Repository { get; }

    public WindowSessions Claude { get; }

    public RepositoryCommands Git { get; }

    internal RepositoryPane RepositoryPane { get; }

    internal SolutionModel Solutions { get; }

    internal FolderPane Pane { get; }

    internal FileCommandBar CommandBar => _commands;

    internal ActivityBar Activity => _activity;

    /// <summary>Where the window is or returns to. Kept while it is closing.</summary>
    public WindowPlacement Placement { get; private set; }

    public event Action? PlacementChanged;

    public nint Handle => TryGetPlatformHandle()?.Handle ?? 0;

    /// <summary>The whole window on the screen, in physical pixels.</summary>
    public PixelRect ScreenArea => new(Position, PixelSize.FromSize(Bounds.Size, RenderScaling));

    /// <summary>The title bar on the screen. Tabs can be dropped anywhere on it.</summary>
    public PixelRect StripArea => new(
        _titleBar.PointToScreen(default), PixelSize.FromSize(_titleBar.Bounds.Size, RenderScaling));

    // Layout

    private Grid CreateTitleBar()
    {
        WindowDecorationProperties.SetElementRole(Strip, WindowDecorationsElementRole.User);
        var drag = new Border { Background = Brushes.Transparent, MinWidth = 40 };
        WindowDecorationProperties.SetElementRole(drag, WindowDecorationsElementRole.TitleBar);
        var minimize = CaptionButton("\uE921", "Minimize", WindowDecorationsElementRole.MinimizeButton,
            () => WindowState = WindowState.Minimized);
        var close = CaptionButton("\uE8BB", "Close", WindowDecorationsElementRole.CloseButton, Close);
        close.Classes.Add("close");

        var bar = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto"),
            Height = TabStrip.StripHeight,
            Background = Brushes.Transparent,
        };
        Control[] parts = [Strip, drag, minimize, _maximize, close];
        for (var i = 0; i < parts.Length; i++)
        {
            Grid.SetColumn(parts[i], i);
            bar.Children.Add(parts[i]);
        }

        // Tabs shrink instead of pushing the window buttons out.
        bar.SizeChanged += (_, e) => Strip.MaxWidth = Math.Max(100, e.NewSize.Width - 46 * 3 - 40);
        return bar;
    }

    private static Button CaptionButton(string glyph, string name, WindowDecorationsElementRole role, Action click)
    {
        var button = Ui.IconButton(glyph, name, click, 46);
        button.Height = TabStrip.StripHeight;
        button.CornerRadius = default;
        button.Focusable = false;
        ((TextBlock)button.Content!).FontSize = 10;
        WindowDecorationProperties.SetElementRole(button, role);
        return button;
    }

    private TextBox CreateFilter()
    {
        var box = new TextBox
        {
            PlaceholderText = "Filter",
            Width = 220,
            Height = 32,
            VerticalContentAlignment = VerticalAlignment.Center,
            InnerRightContent = new Border { Padding = new Thickness(0, 0, 8, 0), Child = Ui.Glyph("\uE71C", 12) },
        };
        AutomationProperties.SetName(box, "Filter this folder");
        box.TextChanged += (_, _) => _shown?.SetFilter(box.Text ?? "");
        box.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Escape or Key.Enter or Key.Down))
                return;
            if (e.Key == Key.Escape)
                box.Text = "";
            FocusList();
            e.Handled = true;
        };
        return box;
    }

    private Border CreateErrorBar()
    {
        var close = Ui.IconButton("\uE711", "Dismiss", () => _shown?.ShowError(null), 28);
        DockPanel.SetDock(close, Dock.Right);
        var icon = Ui.Glyph("\uE783", 16).Themed(TextBlock.ForegroundProperty, "Error");
        icon.Margin = new Thickness(12, 0);
        DockPanel.SetDock(icon, Dock.Left);
        AutomationProperties.SetLiveSetting(_error, AutomationLiveSetting.Assertive);
        return new Border
        {
            IsVisible = false,
            MinHeight = 36,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = new DockPanel
            {
                Children =
                {
                    close, icon,

                    // Git can have a lot to say.
                    new ScrollViewer { Content = _error, MaxHeight = 160, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(0, 6) },
                },
            },
        }.Themed(BackgroundProperty, "Bar").Themed(BorderBrushProperty, "Line");
    }

    private Grid CreateBody(AppSettings settings)
    {
        var body = new Grid
        {
            ColumnDefinitions =
            [
                new ColumnDefinition(settings.NavigationPaneWidth, GridUnitType.Pixel) { MinWidth = 100 },
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star) { MinWidth = 160 },
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(settings.PreviewPaneWidth, GridUnitType.Pixel),
            ],
        }.Themed(BackgroundProperty, "Content");

        Control[] parts = [_navigation, Splitter(), _files, Splitter(), _side];
        for (var i = 0; i < parts.Length; i++)
        {
            Grid.SetColumn(parts[i], i);
            body.Children.Add(parts[i]);
        }

        return body;

        static GridSplitter Splitter() => new GridSplitter { Width = 5, MinWidth = 5, ResizeDirection = GridResizeDirection.Columns }
            .Themed(BackgroundProperty, "Content");
    }

    private Control CreateLayout()
    {
        var navigationButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _back, _forward, _up, _refresh },
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Height = 48, Margin = new Thickness(8, 0) };
        _address.Margin = new Thickness(8, 0);
        Grid.SetColumn(_address, 1);
        Grid.SetColumn(_filter, 2);
        row.Children.AddRange([navigationButtons, _address, _filter]);

        var main = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*") };
        Control[] rows =
        [
            new Border { Child = row }.Themed(BackgroundProperty, "Bar"),
            _commands,
            _activity,
            _errorBar,
            _body,
        ];
        for (var i = 0; i < rows.Length; i++)
        {
            Grid.SetRow(rows[i], i);
            main.Children.Add(rows[i]);
        }

        _content.Children.Add(main);
        // The status bar comes last with the Tab key.
        return new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*,Auto"), Children = { _titleBar, InRow(_content, 1), InRow(_statusBar, 2) },
        };

        static Control InRow(Control control, int row)
        {
            Grid.SetRow(control, row);
            return control;
        }
    }

    // Settings

    internal SettingsPage? SettingsPage { get; private set; }

    /// <summary>The page takes the place of everything between the title bar and the status bar, which stays as it is but hidden.</summary>
    private void OpenSettings()
    {
        if (SettingsPage is not null)
            return;
        SettingsPage = new SettingsPage(_settingsFeature, CloseSettings);
        _content.Children[0].IsVisible = false;

        // Its segments belong to the hidden files. It only shows what the options do.
        _statusBar.IsEnabled = false;
        _content.Children.Add(SettingsPage);
        SettingsPage.Back.Focus();
    }

    internal void CloseSettings()
    {
        if (SettingsPage is not { } page)
            return;
        SettingsPage = null;
        _content.Children.Remove(page);
        _content.Children[0].IsVisible = true;
        _statusBar.IsEnabled = true;
        FocusList();
    }

    /// <summary>What still works while the settings are open. Everything else could reach the hidden files.</summary>
    internal static bool WorksInSettings(AppCommand command) => command is AppCommand.Settings or AppCommand.Cancel
        or AppCommand.NewTab or AppCommand.CloseTab or AppCommand.NextTab or AppCommand.PreviousTab or AppCommand.GoToTab
        or AppCommand.NewWindow or AppCommand.FullScreen;

    private void ConnectList()
    {
        List.OpenRequested += Files.Open;
        List.OpenInNewTabRequested += item => OpenInNewTab(LocationParser.FromPath(item.Path));
        List.MenuRequested += (background, modifiers, at) =>
            _ = Files.ShowMenu(background, modifiers.HasFlag(KeyModifiers.Shift), at is { } point ? List.PointToScreen(point) : null);
        List.DragRequested += DragSelected;
        List.ZoomRequested += step =>
        {
            if (_shown is null)
                return;
            var index = Array.IndexOf(Zoom, _shown.View.Mode) + step;
            if (index >= 0 && index < Zoom.Length)
                _shown.SetMode(Zoom[index]);
        };
        _navigation.OpenInNewTabRequested += OpenInNewTab;
        _navigation.MenuRequested += ShowNavigationMenu;
    }

    // The active tab

    private void ShowActiveTab()
    {
        if (_shown is not null)
        {
            _shown.StateChanged -= UpdateState;
            _shown.SelectionChanged -= UpdateSelection;
            _shown.ItemsChanged -= OnItemsChanged;
            _shown.ViewChanged -= UpdateView;
        }

        _shown = Tabs.Active;
        _files.Tab = _address.Tab = _navigation.Tab = null;
        if (_shown is null)
        {
            Repository.Follow(null);
            Solutions.Follow(null);
            return;
        }

        _files.Tab = _address.Tab = _navigation.Tab = _shown;
        _filter.Text = _shown.Filter;
        _shown.StateChanged += UpdateState;
        _shown.SelectionChanged += UpdateSelection;
        _shown.ItemsChanged += OnItemsChanged;
        _shown.ViewChanged += UpdateView;
        UpdateState();
        UpdateView();
        FocusList();
    }

    private void OnItemsChanged(ItemsChange change)
    {
        UpdateSelection();
        _statusBar.OnFilesChanged();
    }

    private void UpdateState()
    {
        if (_shown is not { } tab)
            return;
        _back.IsEnabled = tab.CanGoBack;
        _forward.IsEnabled = tab.CanGoForward;
        _up.IsEnabled = tab.CanGoUp;

        var canCancel = tab.Pending is not null;
        ((TextBlock)_refresh.Content!).Text = canCancel ? "\uE711" : "\uE72C";
        var name = canCancel ? "Stop loading (Esc)" : "Refresh (F5)";
        ToolTip.SetTip(_refresh, name);
        AutomationProperties.SetName(_refresh, name);

        _error.Text = tab.Error;
        _errorBar.IsVisible = tab.Error is not null;
        if (_filter.Text != tab.Filter && !_filter.IsFocused)
            _filter.Text = tab.Filter;
        _filter.PlaceholderText = $"Filter {tab.Location.DisplayName}";
        UpdateTitle();
        Repository.Follow(tab);
        Solutions.Follow(tab);
        UpdateSelection();
    }

    private void UpdateTitle() => Title = _shown is null ? "fex" : $"{_shown.Location.DisplayName} - fex";

    private void UpdateSelection()
    {
        if (_shown is not { } tab)
            return;
        var selected = tab.Selection.Selected;
        _commands.Update(tab, Files);

        // A hidden pane creates no previews and reads no history.
        var isShown = _settings.Current.ShowPreviewPane;
        var file = isShown && selected is [{ IsFolder: false } only] ? only : null;
        Pane.Update(isShown && file is null);
        Preview.Show(file);
        Preview.IsVisible = isShown && !Pane.IsVisible;
        _statusBar.Update();
    }

    private void UpdateView() => UpdateSelection();

    private void UpdatePrograms()
    {
        Preview.UpdateRunner();
        UpdateSelection();
    }

    private void UpdateSessions()
    {
        Strip.UpdateMarks();
        UpdateSelection();
    }

    private void OnSettingsChanged()
    {
        UpdatePreviewVisibility();
        _activity.IsElsewhere = _settings.Current.StatusBar.TakesProgress;
        Repository.OnSettingsChanged();
        UpdateSelection();
        List.InvalidateVisual();
        SettingsPage?.Update();
    }

    private void UpdatePreviewVisibility()
    {
        var settings = _settings.Current;
        var column = _body.ColumnDefinitions[4];
        if (_side.IsVisible == settings.ShowPreviewPane && column.MinWidth > 0 == settings.ShowPreviewPane)
            return;
        _side.IsVisible = _body.Children[3].IsVisible = settings.ShowPreviewPane;
        column.MinWidth = settings.ShowPreviewPane ? 160 : 0;
        column.Width = new GridLength(settings.ShowPreviewPane ? settings.PreviewPaneWidth : 0);
    }

    /// <summary>Dims cut items. The clipboard may have changed since, which Windows does not tell anyone.</summary>
    public void ShowCutItems()
    {
        var clipboard = _filesFeature.Clipboard;
        var cut = clipboard.IsOwn && clipboard.Get() is { IsCut: true } files ? files.Paths : [];
        foreach (var window in _windows.All)
            window.List.CutPaths = cut.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    internal void FocusList() => List.Focus();

    /// <summary>The changes of the repository. The pane would show the preview of a single file instead.</summary>
    internal void ShowChanges()
    {
        if (_shown?.Selection.Selected is [{ IsFolder: false }])
            _shown.Selection.Clear();
        _settings.Update(s => s with { ShowPreviewPane = true, RepositoryView = RepositoryView.Changes, PrefersSolution = false });
    }

    private void OnRefreshClicked()
    {
        if (_shown?.Pending is not null)
            _shown.Cancel();
        else
            Execute(AppCommand.Refresh);
    }

    // Commands

    public void Execute(AppCommand command, int argument = 0)
    {
        if (_shown is not { } tab)
            return;
        if (SettingsPage is not null)
        {
            if (!WorksInSettings(command))
                return;

            // The page belongs to no tab, so whatever has to do with tabs leads back to them.
            if (command is not (AppCommand.NewWindow or AppCommand.FullScreen))
                CloseSettings();
            if (command is AppCommand.Settings or AppCommand.Cancel)
                return;
        }

        switch (command)
        {
            case AppCommand.Rename: Files.Rename(); break;
            case AppCommand.NewFolder: _ = Files.CreateFolder(); break;
            case AppCommand.Copy: Files.Copy(); break;
            case AppCommand.Cut: Files.Cut(); break;
            case AppCommand.Paste: _ = Files.Paste(); break;
            case AppCommand.Undo: _ = Files.Undo(); break;
            case AppCommand.Delete: _ = Files.Delete(permanently: false); break;
            case AppCommand.DeletePermanently: _ = Files.Delete(permanently: true); break;
            case AppCommand.CopyAsPath: _ = Files.CopyAsPath(); break;
            case AppCommand.Properties: _ = Files.ShowProperties(); break;
            case AppCommand.Back: tab.GoBack(); break;
            case AppCommand.Forward: tab.GoForward(); break;
            case AppCommand.Up: tab.GoUp(); break;
            case AppCommand.Open: Files.Open(); break;
            case AppCommand.Refresh:
                tab.Refresh();
                Repository.Refresh();
                Solutions.Refresh();
                break;
            case AppCommand.EditAddress: _address.BeginEdit(); break;
            case AppCommand.Filter:
                _filter.Focus();
                _filter.SelectAll();
                break;
            case AppCommand.Cancel: Cancel(tab); break;
            case AppCommand.NewTab: Tabs.Add(_opener.Open(tab.Location)); break;
            case AppCommand.CloseTab: CloseTab(tab); break;
            case AppCommand.NewWindow: _windows.Open(tab.Location); break;
            case AppCommand.NextTab: Tabs.ActivateNeighbour(1); break;
            case AppCommand.PreviousTab: Tabs.ActivateNeighbour(-1); break;
            case AppCommand.GoToTab: Tabs.ActivateNumber(argument); break;
            case AppCommand.SelectAll: tab.Selection.SelectAll(); break;
            case AppCommand.SetView: tab.SetMode((FolderViewMode)argument); break;
            case AppCommand.TogglePreview:
                _settings.Update(s => s with { ShowPreviewPane = !s.ShowPreviewPane });
                break;
            case AppCommand.FullScreen: ToggleFullScreen(); break;
            case AppCommand.Settings: OpenSettings(); break;
            default: throw new ArgumentOutOfRangeException(nameof(command));
        }
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Strip.CancelDrag())
        {
            e.Handled = true;
            return;
        }

        var focused = FocusManager?.GetFocusedElement();

        // Keys for files, such as Delete, must not reach files while the user is somewhere else.
        var isElsewhere = focused is TextBox or SelectableTextBlock
            || focused is Visual visual && (Pane.IsVisualAncestorOf(visual) || Preview.IsVisualAncestorOf(visual)
                || _statusBar.IsVisualAncestorOf(visual));
        var shortcut = Shortcuts.Find(e.Key, e.KeyModifiers, isElsewhere);
        if (shortcut is null)
            return;

        // Enter also presses buttons and opens tree nodes; it opens files only from the file list.
        if (shortcut.Command == AppCommand.Open && focused != List)
            return;
        if (SettingsPage is not null && !WorksInSettings(shortcut.Command))
            return;
        Execute(shortcut.Command, shortcut.Argument);
        e.Handled = true;
    }

    /// <summary>The extra mouse buttons go back and forward.</summary>
    private void OnPreviewPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var properties = e.GetCurrentPoint(this).Properties;
        if (properties.IsXButton1Pressed)
            Execute(AppCommand.Back);
        else if (properties.IsXButton2Pressed)
            Execute(AppCommand.Forward);
        else
            return;
        e.Handled = true;
    }

    private void Cancel(TabViewModel tab)
    {
        if (tab.IsLoading)
            tab.Cancel();
        else if (tab.Error is not null)
            tab.ShowError(null);
        else
            tab.Selection.Clear();
    }

    private void OpenInNewTab(Location location) => Tabs.Add(_opener.Open(location), activate: false);

    private void CloseTab(TabViewModel tab)
    {
        Tabs.Remove(tab);
        tab.Dispose();
        if (Tabs.All.Count == 0)
            Close();
    }

    private void ShowNavigationMenu(NavigationNode node, Control at, bool atPointer)
    {
        if (node.Location is not FolderLocation folder)
            return;
        var isPinned = _settings.Pins.Contains(folder);
        var menu = new MenuFlyout();
        Add("Open in new tab", () => OpenInNewTab(folder));
        Add("Open in new window", () => _windows.Open(folder));
        Add(isPinned ? "Unpin from Quick access" : "Pin to Quick access", () => TogglePin(folder));
        menu.ShowAt(at, atPointer);

        void Add(string text, Action action)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
    }

    public void TogglePin(FolderLocation folder)
    {
        if (_settings.Pins.Contains(folder))
            _settings.Unpin(folder);
        else
            _settings.Pin(folder);
    }

    /// <summary>Asks a question with two answers. Closing the dialog counts as the second one.</summary>
    internal Task<bool> Ask(string title, string question, string yes, string no) =>
        new MessageWindow(title, question, yes, no).ShowDialog<bool>(this);

    /// <summary>Asks a question with several answers. The result is the index of the answer, or -1.</summary>
    internal Task<int> AskForChoice(string question, IReadOnlyList<string> explanation, IReadOnlyList<string> answers) =>
        new ChoiceWindow(question, explanation, answers).ShowDialog<int>(this);

    /// <summary>Asks for a line of text. The result is null if the user cancels.</summary>
    internal Task<string?> AskForText(string title, string label, string yes) => new InputWindow(title, label, yes).ShowDialog<string?>(this);

    /// <summary>Shows a changed file in its folder. The folder of a deleted file may be gone as well.</summary>
    private void Reveal(GitChange change)
    {
        if (_shown is not { } tab || Repository.State is not { } state)
            return;
        var path = Path.Combine(state.Root, change.Path.Replace('/', '\\'));
        var folder = Path.GetDirectoryName(path)!;
        while (!Directory.Exists(folder) && Path.GetDirectoryName(folder) is { } parent && folder.Length > state.Root.Length)
            folder = parent;
        Reveal(tab, folder, Path.GetFileName(path));
    }

    /// <summary>
    /// A document can come from anywhere. Its links open websites and show files in their folder, but never open a file.
    /// </summary>
    private async Task FollowLink(string document, string address)
    {
        if (_shown is not { } tab)
            return;
        if (DocumentLink.IsWeb(address, out var web))
        {
            if (await _programs.Launcher.OpenWebsite(web) is { } error)
                tab.ShowError(error);
            return;
        }

        // The document may be on a slow network drive.
        var (path, isFolder) = await Task.Run(() =>
        {
            var target = RelativeReference.Resolve(document, address);
            return (target is not null && Path.Exists(target) ? target : null, Directory.Exists(target));
        });
        if (path is null || _shown != tab)
            return;
        if (isFolder)
            Reveal(tab, path, null);
        else
            Reveal(tab, Path.GetDirectoryName(path)!, Path.GetFileName(path));
    }

    /// <param name="name">What to select there.</param>
    private static void Reveal(TabViewModel tab, string folder, string? name)
    {
        if (LocationParser.FromPath(folder) is not FolderLocation target)
            return;
        if (tab.Location.Equals(target))
        {
            Select();
            return;
        }

        tab.StateChanged += OnNavigated;
        tab.Navigate(target);

        void OnNavigated()
        {
            if (tab.Pending is not null)
                return;
            tab.StateChanged -= OnNavigated;
            if (tab.Location.Equals(target))
                Select();
        }

        void Select()
        {
            if (name is null)
                return;
            tab.SetFilter("");
            tab.Selection.SelectWhenPresent([name]);
        }
    }

    // Dragging files

    private void DragSelected()
    {
        if (_shown is not { } tab || tab.Selection.Selected is not { Count: > 0 } items)
            return;
        try
        {
            _filesFeature.DragSource.Drag([.. items.Select(i => i.Path)]);
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException)
        {
            tab.ShowError(e.Message);
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        SwitchTabUnder(e);
        if (SettingsPage is not null)
            e.DragEffects = DragDropEffects.None;
        else if (PinTarget(e) is not null)
            e.DragEffects = DragDropEffects.Link;
        else
            e.DragEffects = DropTarget(e) is { } target ? EffectFor(e, target.Folder) : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>Holding files over a tab brings it to the front.</summary>
    private void SwitchTabUnder(DragEventArgs e)
    {
        var tab = Strip.Items.FirstOrDefault(v => new Rect(v.Bounds.Size).Contains(e.GetPosition(v)));
        if (tab != _dropTab)
        {
            _dropTab = tab;
            _dropTabSince = Environment.TickCount64;
        }
        else if (tab is not null && Environment.TickCount64 - _dropTabSince > 500)
        {
            Tabs.Activate(tab.Tab);
        }
    }

    private (TabViewModel Tab, FolderLocation Folder)? DropTarget(DragEventArgs e)
    {
        if (_shown is not { } tab || !e.DataTransfer.Contains(DataFormat.File))
            return null;
        var position = e.GetPosition(List);
        if (!new Rect(List.Bounds.Size).Contains(position))
        {
            List.SetDropPosition(null);
            return null;
        }

        var item = List.SetDropPosition(position);
        var folder = item is null ? tab.Location : LocationParser.FromPath(item.Path);
        return folder is FolderLocation target ? (tab, target) : null;
    }

    /// <summary>
    /// Where a drop on Quick access pins the dragged folders. It is always reported as a link, because the source may
    /// delete the originals after a move.
    /// </summary>
    private (int Index, IReadOnlyList<FolderLocation> Folders)? PinTarget(DragEventArgs e)
    {
        var position = e.GetPosition(_navigation);
        var folders = new Rect(_navigation.Bounds.Size).Contains(position) && e.DragEffects.HasFlag(DragDropEffects.Link)
            ? DraggedFolders(e)
            : [];
        return _navigation.SetDropPosition(folders.Count > 0 ? position : null) is { } index ? (index, folders) : null;
    }

    /// <summary>Empty if a file is among them. Kept while dragging, because asking a network share can be slow.</summary>
    private IReadOnlyList<FolderLocation> DraggedFolders(DragEventArgs e)
    {
        if (_draggedFolders is { } known && known.Data == e.DataTransfer)
            return known.Folders;
        var paths = PathsOf(e);
        IReadOnlyList<FolderLocation> folders = paths.All(Directory.Exists)
            ? [.. paths.Select(LocationParser.FromPath).OfType<FolderLocation>()]
            : [];
        _draggedFolders = (e.DataTransfer, folders);
        return folders;
    }

    private static DragDropEffects EffectFor(DragEventArgs e, FolderLocation target)
    {
        var paths = PathsOf(e);

        // A folder cannot be put into itself, and dropping a file where it already is does nothing.
        if (paths.Count == 0 || paths.Any(p => IsSameOrInside(target.Path, p)))
            return DragDropEffects.None;
        var effect = ChooseEffect(paths[0], target, e.KeyModifiers);
        var stays = effect == FileDropEffects.Move && paths.All(p =>
            string.Equals(Path.GetDirectoryName(p), target.Path, StringComparison.OrdinalIgnoreCase));
        return stays ? DragDropEffects.None : effect == FileDropEffects.Move ? DragDropEffects.Move : DragDropEffects.Copy;
    }

    private static bool IsSameOrInside(string path, string folder) =>
        string.Equals(path, folder, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    /// <summary>Move on the same drive and copy to another one, unless Shift or Ctrl say otherwise.</summary>
    internal static FileDropEffects ChooseEffect(string source, FolderLocation target, KeyModifiers modifiers)
    {
        if (modifiers.HasFlag(KeyModifiers.Control))
            return FileDropEffects.Copy;
        if (modifiers.HasFlag(KeyModifiers.Shift))
            return FileDropEffects.Move;
        var sameDrive = string.Equals(
            Path.GetPathRoot(source), Path.GetPathRoot(target.Path), StringComparison.OrdinalIgnoreCase);
        return sameDrive ? FileDropEffects.Move : FileDropEffects.Copy;
    }

    private static List<string> PathsOf(DragEventArgs e) =>
        [.. e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).OfType<string>() ?? []];

    private void OnDrop(object? sender, DragEventArgs e)
    {
        var isCovered = SettingsPage is not null;
        var pin = isCovered ? null : PinTarget(e);
        var target = isCovered ? null : DropTarget(e);
        EndDrop();
        _draggedFolders = null;
        e.Handled = true;
        if (pin is { } pinned)
        {
            _settings.PinAt(pinned.Index, pinned.Folders);
            e.DragEffects = DragDropEffects.Link;
            return;
        }

        if (target is not { } drop || EffectFor(e, drop.Folder) is var effect && effect == DragDropEffects.None)
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }

        _ = Files.Transfer(drop.Tab, PathsOf(e), drop.Folder, move: effect == DragDropEffects.Move);

        // The move is done here. Reporting it as a move would make some programs delete the originals as well.
        e.DragEffects = DragDropEffects.Copy;
    }

    private void EndDrop()
    {
        _dropTab = null;
        List.SetDropPosition(null);
        _navigation.SetDropPosition(null);
    }

    protected override Avalonia.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new ExplorerWindowAutomationPeer(this);

    // Window state

    private void ToggleMaximized() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void ToggleFullScreen()
    {
        if (WindowState == WindowState.FullScreen)
        {
            WindowState = _beforeFullScreen;
        }
        else
        {
            _beforeFullScreen = WindowState;
            WindowState = WindowState.FullScreen;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != WindowStateProperty || _maximize is null)
            return;
        UpdatePlacement();
        Repository.SetMinimized(WindowState == WindowState.Minimized);
        var isMaximized = WindowState == WindowState.Maximized;
        ((TextBlock)_maximize.Content!).Text = isMaximized ? "\uE923" : "\uE922";
        AutomationProperties.SetName(_maximize, isMaximized ? "Restore" : "Maximize");
        _titleBar.IsVisible = WindowState != WindowState.FullScreen;
    }

    /// <summary>Puts a window that is not visible yet where it was, or on a display that is connected.</summary>
    internal void Place(WindowPlacement placement)
    {
        placement = WindowPlacements.Fit(placement, WindowPlacements.DisplaysOf(this), new Size(MinWidth, MinHeight));
        WindowStartupLocation = WindowStartupLocation.Manual;
        (Width, Height) = (placement.Width, placement.Height);
        Position = new PixelPoint(placement.X, placement.Y);
        WindowState = placement.IsMaximized ? WindowState.Maximized : WindowState.Normal;
        Placement = placement;
    }

    private void UpdatePlacement()
    {
        // Windows moves a window before it reports that it is maximized or minimized, so the state is looked at later.
        if (_placementChanging)
            return;
        _placementChanging = true;
        Dispatcher.UIThread.Post(() =>
        {
            _placementChanging = false;
            if (!IsVisible)
                return;
            var placement = WindowState switch
            {
                WindowState.Normal => new WindowPlacement(Position.X, Position.Y, Bounds.Width, Bounds.Height, false),
                WindowState.Maximized => Placement with { IsMaximized = true },
                WindowState.FullScreen => Placement with { IsMaximized = _beforeFullScreen == WindowState.Maximized },
                _ => Placement,
            };
            if (placement == Placement)
                return;
            Placement = placement;
            PlacementChanged?.Invoke();
        });
    }

    /// <summary>For a window whose last tab has moved to another one.</summary>
    internal void CloseEmpty()
    {
        if (Tabs.All.Count == 0)
            Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _settings.Changed -= OnSettingsChanged;
        _programs.Search.Changed -= UpdatePrograms;
        _updates.Changed -= _commands.UpdateRestart;
        Preview.Dispose();
        Claude.Changed -= UpdateSessions;
        Claude.Close();
        _statusBar.Close();
        _activities.Close();
        Repository.Dispose();
        Solutions.Dispose();

        // All of them end first. A tab that is taken out activates the next one, which would then open its folder.
        var tabs = Tabs.All.ToList();
        foreach (var tab in tabs)
            tab.Dispose();
        foreach (var tab in tabs)
            Tabs.Remove(tab);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        _settings.Update(s => s with
        {
            IsMaximized = WindowState == WindowState.Maximized,
            WindowWidth = WindowState == WindowState.Normal ? Bounds.Width : s.WindowWidth,
            WindowHeight = WindowState == WindowState.Normal ? Bounds.Height : s.WindowHeight,
            NavigationPaneWidth = _navigation.Bounds.Width > 0 ? _navigation.Bounds.Width : s.NavigationPaneWidth,
            PreviewPaneWidth = _side.IsVisible && _side.Bounds.Width > 0 ? _side.Bounds.Width : s.PreviewPaneWidth,
        });
    }
}
