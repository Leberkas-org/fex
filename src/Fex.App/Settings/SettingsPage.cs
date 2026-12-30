using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Fex.App.Appearance;
using Fex.App.Updates;
using Fex.Core.Settings;
using Fex.Core.StatusBar;

namespace Fex.App.Settings;

/// <summary>The options of the app. Lies over the files while it is open; changes apply at once.</summary>
internal sealed class SettingsPage : Border
{
    private readonly SettingsStore _settings;
    private readonly IExplorerKey? _explorerKey;
    private readonly Action<Action> _post;
    private readonly TextBlock _explorerKeyNote = Note();
    private readonly TextBlock _explorerKeyError = Note().Themed(TextBlock.ForegroundProperty, "Error");
    private readonly StackPanel _hooks = new() { Spacing = 4 };
    private IReadOnlyList<string>? _shownHooks;
    private Task _explorerKeyWork = Task.CompletedTask;
    private int _explorerKeyRequests;
    private bool _isUpdating;

    /// <param name="close">Closes this page.</param>
    public SettingsPage(SettingsFeature feature, Action<Action> post, Action close)
    {
        _settings = feature.Store;
        _explorerKey = feature.ExplorerKey;
        _post = post;
        this.Themed(BackgroundProperty, "Content");
        AutomationProperties.SetName(this, "Settings");

        Back = Ui.IconButton("\uE72B", "Close settings (Esc)", close);
        var title = new TextBlock { Text = "Settings", FontSize = 20, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetHeadingLevel(title, 1);

        ExplorerKey = Switch("Open fex with Windows+E", isOn => SetExplorerKey(isOn));
        ExplorerKey.IsEnabled = _explorerKey is not null;
        AutomationProperties.SetLiveSetting(_explorerKeyNote, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(_explorerKeyError, AutomationLiveSetting.Assertive);
        _explorerKeyError.IsVisible = false;
        JumpList = Switch("Quick access in the taskbar menu", isOn => _settings.Update(s => s with { ShowJumpList = isOn }));
        JumpList.IsEnabled = feature.HasJumpList;
        Extensions = Switch("File name extensions", isOn => _settings.Update(s => s with { ShowExtensions = isOn }));
        HiddenItems = Switch("Hidden items", isOn => _settings.Update(s => s with { ShowHiddenItems = isOn }));
        PreviewPane = Switch("Preview pane", isOn => _settings.Update(s => s with { ShowPreviewPane = isOn }));
        Pictures = Switch("Profile pictures (Gravatar)", isOn => _settings.Update(s => s with { ProfilePictures = isOn }));
        var picturesNote = Note("Shows pictures of commit authors. fex sends a hash of each shown author's email address to gravatar.com.");
        AutomationProperties.SetHelpText(Pictures, picturesNote.Text!);

        Powerline = StatusBarSwitch("Powerline", (o, isOn) => o with { IsPowerline = isOn });
        BarStyle = Choice("Style", ["Colorful", "Subtle"], i => UpdateStatusBar(o => o with { Style = (StatusBarStyle)i }));
        BranchPlaces = Choice("Show the branch in", ["Status bar", "Command bar", "Both"], i => UpdateStatusBar(o => o with { BranchPlace = (BranchPlace)i }));
        RemoteButtons = StatusBarSwitch("Fetch, Pull and Push in the command bar", (o, isOn) => o with { HasRemoteButtons = isOn });
        ShowSelection = StatusBarSwitch("Selection", (o, isOn) => o with { ShowSelection = isOn });
        ShowSync = StatusBarSwitch("Ahead and behind", (o, isOn) => o with { ShowSync = isOn });
        ShowChanges = StatusBarSwitch("Changes and conflicts", (o, isOn) => o with { ShowChanges = isOn });
        ShowOperation = StatusBarSwitch("Unfinished merge or rebase", (o, isOn) => o with { ShowOperation = isOn });
        ShowProgress = StatusBarSwitch("Progress of git commands", (o, isOn) => o with { ShowProgress = isOn });
        ShowFreeSpace = StatusBarSwitch("Free space", (o, isOn) => o with { ShowFreeSpace = isOn });

        var options = new StackPanel
        {
            MaxWidth = 640,
            Margin = new Thickness(24, 4, 24, 24),
            Children =
            {
                Heading("Windows"),
                Option(ExplorerKey, _explorerKeyNote, _explorerKeyError),
                Described(JumpList, feature.HasJumpList
                    ? "Right-click fex in the taskbar to open a pinned folder. The names of the folders are visible there."
                    : "Not available in a copy of fex for testing."),
                Heading("Files"),
                Option(Extensions), Option(HiddenItems), Option(PreviewPane),
                Heading("Status bar"),
                Described(Powerline, "Shows the folder and its repository as segments. Off, the status bar is plain text and git stays in the command bar."),
                Option(BarStyle), Option(BranchPlaces), Option(RemoteButtons),
                Described(ShowSelection, "Number and size of the selected files."),
                Described(ShowSync, "Commits to push and to pull. A click offers Fetch, Pull and Push."),
                Described(ShowChanges, "fex then checks for changes in the background. This can be slow in very large repositories."),
                Option(ShowOperation),
                Described(ShowProgress, "Fills a segment instead of moving the files down."),
                Described(ShowFreeSpace, "Of the drive that holds the folder."),
                Heading("Git"),
                Option(Pictures, picturesNote),
                Card(new StackPanel { Spacing = 8, Children = { Text("Repositories whose hooks always run"), _hooks } }),
            },
        };

        // Can be copied with the mouse, but the Tab key goes straight to the options.
        Version = new SelectableTextBlock { Text = AppVersion.Text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) }
            .Themed(SelectableTextBlock.ForegroundProperty, "SecondaryText");
        KeyboardNavigation.SetIsTabStop(Version, false);
        DockPanel.SetDock(Version, Dock.Right);
        var header = new DockPanel
        {
            Margin = new Thickness(12, 10),
            Children = { Version, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { Back, title } } },
        };
        DockPanel.SetDock(header, Dock.Top);
        Child = new DockPanel
        {
            Children = { header, new ScrollViewer { Content = options, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled } },
        };

        ShowExplorerKey(new ExplorerKeyState(ExplorerKeyOwner.Windows));
        Update();
        ReadExplorerKey();
    }

    internal Button Back { get; }

    internal SelectableTextBlock Version { get; }

    internal ToggleSwitch ExplorerKey { get; }

    internal ToggleSwitch JumpList { get; }

    internal ToggleSwitch Extensions { get; }

    internal ToggleSwitch HiddenItems { get; }

    internal ToggleSwitch PreviewPane { get; }

    internal ToggleSwitch Pictures { get; }

    internal ToggleSwitch Powerline { get; }

    internal ComboBox BarStyle { get; }

    internal ComboBox BranchPlaces { get; }

    internal ToggleSwitch RemoteButtons { get; }

    internal ToggleSwitch ShowSelection { get; }

    internal ToggleSwitch ShowSync { get; }

    internal ToggleSwitch ShowChanges { get; }

    internal ToggleSwitch ShowOperation { get; }

    internal ToggleSwitch ShowProgress { get; }

    internal ToggleSwitch ShowFreeSpace { get; }

    /// <summary>What only counts with Powerline.</summary>
    internal IReadOnlyList<Control> PowerlineOptions =>
        [BarStyle, BranchPlaces, RemoteButtons, ShowSelection, ShowSync, ShowChanges, ShowOperation, ShowProgress, ShowFreeSpace];

    internal string? ExplorerKeyNote => _explorerKeyNote.Text;

    internal string? ExplorerKeyError => _explorerKeyError.IsVisible ? _explorerKeyError.Text : null;

    internal IEnumerable<Button> RemoveHookButtons => _hooks.Children.OfType<DockPanel>().Select(r => r.Children.OfType<Button>().Single());

    /// <summary>Follows changes made in menus and other windows.</summary>
    public void Update()
    {
        var settings = _settings.Current;
        _isUpdating = true;
        JumpList.IsChecked = JumpList.IsEnabled && settings.ShowJumpList;
        Extensions.IsChecked = settings.ShowExtensions;
        HiddenItems.IsChecked = settings.ShowHiddenItems;
        PreviewPane.IsChecked = settings.ShowPreviewPane;

        // Not decided yet looks like off, but stays undecided until the user changes it.
        Pictures.IsChecked = settings.ProfilePictures == true;
        var bar = settings.StatusBar;
        Powerline.IsChecked = bar.IsPowerline;
        BarStyle.SelectedIndex = (int)bar.Style;
        BranchPlaces.SelectedIndex = (int)bar.BranchPlace;
        RemoteButtons.IsChecked = bar.HasRemoteButtons;
        ShowSelection.IsChecked = bar.ShowSelection;
        ShowSync.IsChecked = bar.ShowSync;
        ShowChanges.IsChecked = bar.ShowChanges;
        ShowOperation.IsChecked = bar.ShowOperation;
        ShowProgress.IsChecked = bar.ShowProgress;
        ShowFreeSpace.IsChecked = bar.ShowFreeSpace;
        foreach (var option in PowerlineOptions)
            option.IsEnabled = bar.IsPowerline;
        _isUpdating = false;
        ShowHooks(settings.HookRepositories);
    }

    private void ShowHooks(IReadOnlyList<string> repositories)
    {
        if (_shownHooks is not null && _shownHooks.SequenceEqual(repositories))
            return;
        _shownHooks = repositories;
        _hooks.Children.Clear();
        if (repositories.Count == 0)
        {
            _hooks.Children.Add(Note("No repository. fex asks before it runs hooks."));
            return;
        }

        foreach (var root in repositories)
        {
            var remove = Ui.IconButton("\uE711", $"Stop always running hooks in {root}", null, 32);
            remove.Click += (_, _) => RemoveHook(root);
            DockPanel.SetDock(remove, Dock.Right);
            _hooks.Children.Add(new DockPanel { Children = { remove, Text(root) } });
        }
    }

    private void RemoveHook(string root)
    {
        var index = _shownHooks!.ToList().IndexOf(root);
        _settings.ApproveHooks(root, false);

        // The pressed button is gone. The keyboard goes on with the next one.
        var left = RemoveHookButtons.ToList();
        (left.Count > 0 ? left[Math.Min(index, left.Count - 1)] : Back).Focus();
    }

    /// <summary>Looks who has the shortcut, because any program can change that.</summary>
    public void ReadExplorerKey()
    {
        if (_explorerKey is { } key)
            Run(() => (null, key.Read()), keepError: true);
    }

    private void SetExplorerKey(bool isOn)
    {
        if (_explorerKey is { } key)
            Run(() => (key.Set(isOn), key.Read()), keepError: false);
    }

    /// <summary>One after the other in the background. Only the last result is shown.</summary>
    private void Run(Func<(string? Error, ExplorerKeyState State)> work, bool keepError)
    {
        var number = ++_explorerKeyRequests;
        _explorerKeyWork = _explorerKeyWork.ContinueWith(_ =>
        {
            var (error, state) = work();
            _post(() =>
            {
                if (!keepError)
                {
                    _explorerKeyError.Text = $"Windows+E could not be changed. {error}";
                    _explorerKeyError.IsVisible = error is not null;
                }

                if (number == _explorerKeyRequests)
                    ShowExplorerKey(state);
            });
        }, TaskScheduler.Default);
    }

    private void ShowExplorerKey(ExplorerKeyState state)
    {
        _isUpdating = true;
        ExplorerKey.IsChecked = state.Owner == ExplorerKeyOwner.App;
        _isUpdating = false;
        _explorerKeyNote.Text = _explorerKey is null ? "Needs a copy of fex that was installed with its setup program."
            : state.Owner == ExplorerKeyOwner.Other ? $"Windows+E now opens {state.Program}. Turning this on replaces it."
            : "Also works while fex is closed. Turn it off to open Windows Explorer again.";
        AutomationProperties.SetHelpText(ExplorerKey, _explorerKeyNote.Text);
    }

    private ToggleSwitch Switch(string name, Action<bool> changed)
    {
        var control = new ToggleSwitch { OnContent = "On", OffContent = "Off", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(control, name);
        control.IsCheckedChanged += (_, _) =>
        {
            if (!_isUpdating)
                changed(control.IsChecked == true);
        };
        return control;
    }

    private void UpdateStatusBar(Func<StatusBarOptions, StatusBarOptions> change) => _settings.Update(s => s with { StatusBar = change(s.StatusBar) });

    private ToggleSwitch StatusBarSwitch(string name, Func<StatusBarOptions, bool, StatusBarOptions> change) =>
        Switch(name, isOn => UpdateStatusBar(o => change(o, isOn)));

    private ComboBox Choice(string name, IReadOnlyList<string> texts, Action<int> changed)
    {
        var control = new ComboBox { ItemsSource = texts, MinWidth = 140, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(control, name);
        control.SelectionChanged += (_, _) =>
        {
            if (!_isUpdating && control.SelectedIndex >= 0)
                changed(control.SelectedIndex);
        };
        return control;
    }

    /// <summary>The note is read together with the name.</summary>
    private static Border Described(Control control, string note)
    {
        AutomationProperties.SetHelpText(control, note);
        return Option(control, Note(note));
    }

    private static Border Option(Control control, params Control[] notes)
    {
        var texts = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center, Children = { Text(AutomationProperties.GetName(control)!) } };
        texts.Children.AddRange(notes);
        DockPanel.SetDock(control, Dock.Right);
        control.Margin = new Thickness(16, 0, 0, 0);
        return Card(new DockPanel { Children = { control, texts } });
    }

    private static Border Card(Control content) => new Border
    {
        Padding = new Thickness(16, 8),
        Margin = new Thickness(0, 0, 0, 4),
        MinHeight = 48,
        CornerRadius = new CornerRadius(4),
        BorderThickness = new Thickness(1),
        Child = content,
    }.Themed(BackgroundProperty, "Bar").Themed(BorderBrushProperty, "Line");

    private static TextBlock Heading(string text)
    {
        var heading = new TextBlock { Text = text, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 16, 0, 8) };
        AutomationProperties.SetHeadingLevel(heading, 2);
        return heading;
    }

    private static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

    private static TextBlock Note(string? text = null) =>
        new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap }.Themed(TextBlock.ForegroundProperty, "SecondaryText");
}
