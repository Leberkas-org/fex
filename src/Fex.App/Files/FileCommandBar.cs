using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Fex.App.Appearance;
using Fex.App.Git;
using Fex.App.Programs;
using Fex.App.Tabs;
using Fex.App.Updates;
using Fex.App.Windows;
using Fex.Core.Files;
using Fex.Core.Navigation;
using Fex.Core.Settings;

namespace Fex.App.Files;

/// <summary>The row of commands above the file list.</summary>
public sealed class FileCommandBar : Border
{
    private readonly ExplorerWindow _window;
    private readonly SettingsStore _settings;
    private readonly ImageCache _images;
    private readonly ProgramSearch _programs;
    private readonly AppUpdates _updates;
    private readonly Button _new, _cut, _copy, _paste, _rename, _delete;
    private readonly TextBlock _branchName = new() { FontSize = 12, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 180 };
    private readonly TextBlock _branchCounts = new() { FontSize = 12 };
    private readonly StackPanel _git, _edit;
    private readonly List<TextBlock> _gitTexts = [], _otherTexts = [];

    public FileCommandBar(ExplorerWindow window, SettingsStore settings, ImageCache images, ProgramSearch programs, AppUpdates updates)
    {
        _window = window;
        _settings = settings;
        _images = images;
        _programs = programs;
        _updates = updates;
        Height = 44;
        Padding = new Thickness(8, 0);
        BorderThickness = new Thickness(0, 1, 0, 1);
        this.Themed(BackgroundProperty, "Bar").Themed(BorderBrushProperty, "Line");

        _new = Command("\uE710", "New folder (Ctrl+Shift+N)", AppCommand.NewFolder, "New");
        _cut = Command("\uE8C6", "Cut (Ctrl+X)", AppCommand.Cut);
        _copy = Command("\uE8C8", "Copy (Ctrl+C)", AppCommand.Copy);
        _paste = Command("\uE77F", "Paste (Ctrl+V)", AppCommand.Paste);
        _rename = Command("\uE8AC", "Rename (F2)", AppCommand.Rename);
        _delete = Command("\uE74D", "Delete (Del)", AppCommand.Delete);
        var sort = Menu("\uE8CB", "Sort", SortItems);
        var view = Menu("\uE8A9", "View", ViewItems);
        var preview = Command("\uE8A1", "Preview pane (Alt+P)", AppCommand.TogglePreview, "Preview");
        _otherTexts.AddRange(new[] { _new, sort, view, preview }.Select(TextOf));

        Branch = Ui.FlatButton(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 7,
            Children = { _branchName, _branchCounts.Themed(TextBlock.ForegroundProperty, "SecondaryText"), Ui.Glyph("\uE70D", 8) },
        });
        Branch.Click += (_, _) => ShowBranchMenu(Branch, PlacementMode.BottomEdgeAlignedLeft);
        Branch.Padding = new Thickness(10, 0);
        Branch.Height = 32;
        Fetch = GitButton("\uE895", "Fetch", () => _window.Git.Fetch());
        Pull = GitButton("\uE896", "Pull", () => _window.Git.Pull());
        Push = GitButton("\uE898", "Push", () => _window.Git.Push());
        _gitTexts.AddRange(new[] { Fetch, Pull, Push }.Select(TextOf));
        _git = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, IsVisible = false, Children = { Separator(), Branch, Fetch, Pull, Push } };
        DockPanel.SetDock(preview, Dock.Right);
        Settings = Command("\uE713", "Settings (F12)", AppCommand.Settings);
        Settings.Margin = new Thickness(4, 0, 0, 0);
        DockPanel.SetDock(Settings, Dock.Right);
        Editor = Ui.IconButton("", "Open in VS Code", () => _ = _window.Files.OpenInEditor());
        Editor.Margin = new Thickness(4, 0);
        Editor.IsVisible = false;
        DockPanel.SetDock(Editor, Dock.Right);
        PowerShell = Ui.IconButton("\uE756", "Open in PowerShell", () => _ = _window.Files.OpenPowerShell());
        PowerShell.Margin = new Thickness(4, 0, 0, 0);
        PowerShell.IsEnabled = false;
        DockPanel.SetDock(PowerShell, Dock.Right);
        ClaudeCode = Ui.IconButton("", "Start Claude Code here", () => _ = _window.Files.StartClaudeCode());
        ClaudeCode.IsVisible = false;
        DockPanel.SetDock(ClaudeCode, Dock.Right);
        Sessions = Ui.IconButton("", "Claude sessions", () => _window.Claude.ShowList(Sessions!, PlacementMode.BottomEdgeAlignedRight), 20);
        Sessions.Content = Ui.Glyph("\uE70D", 8);
        Sessions.IsVisible = false;
        DockPanel.SetDock(Sessions, Dock.Right);
        Restart = Ui.IconButton("", "Restart to update", updates.Restart);
        AddText(Restart, "\uE777", "Restart to update");
        ToolTip.SetShowOnDisabled(Restart, true);
        DockPanel.SetDock(Restart, Dock.Right);

        _edit = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4, Children = { Separator(), _cut, _copy, _paste, _rename, _delete },
        };
        Commands = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = true,
            Children = { _new, _edit, Separator(), sort, view, _git },
        };
        Child = new DockPanel
        {
            Children =
            {
                Settings,
                preview,
                Editor,
                PowerShell,
                Sessions,
                ClaudeCode,
                Restart,
                Commands,
            },
        };
        UpdateRestart();
    }

    /// <summary>The left part. Cut off where there is no space for it.</summary>
    internal StackPanel Commands { get; }

    internal Button Branch { get; }

    internal Button Fetch { get; }

    internal Button Pull { get; }

    internal Button Push { get; }

    /// <summary>Hidden unless VS Code is installed.</summary>
    internal Button Editor { get; }

    internal Button PowerShell { get; }

    /// <summary>Hidden unless Claude Code is installed.</summary>
    internal Button ClaudeCode { get; }

    /// <summary>Hidden unless Claude Code has background sessions.</summary>
    internal Button Sessions { get; }

    internal Button Settings { get; }

    /// <summary>Hidden until a new version is ready.</summary>
    internal Button Restart { get; }

    internal bool HasGit => _git.IsVisible;

    /// <summary>The menu while it is open.</summary>
    internal BranchMenu? OpenMenu { get; private set; }

    private Button GitButton(string glyph, string name, Func<Task> run)
    {
        var button = Ui.IconButton(glyph, name, () => _ = run());
        AddText(button, glyph, name);
        return button;
    }

    private static TextBlock TextOf(Button button) => (TextBlock)((StackPanel)button.Content!).Children[1];

    /// <summary>Without enough space, the icons have to do.</summary>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateTexts();
    }

    private void UpdateTexts()
    {
        var width = Bounds.Width - 76 - (ClaudeCode.IsVisible ? 40 : 0) - (Sessions.IsVisible ? 20 : 0) - (Restart.IsVisible ? 44 : 0)
            + (HasGit && !Branch.IsVisible ? 100 : 0);
        foreach (var text in _gitTexts)
            text.IsVisible = width >= 1000;
        foreach (var text in _otherTexts)
            text.IsVisible = width >= (HasGit ? 800 : 580);

        // These have shortcuts and are in the menu of the files as well.
        _edit.IsVisible = width >= (HasGit ? 690 : 425);
        TextOf(Restart).IsVisible = width >= (HasGit ? 1130 : 700);
        _branchName.MaxWidth = width >= 1000 ? 180 : 110;
    }

    /// <summary>Follows the search for new versions and the operations that a restart would interrupt.</summary>
    internal void UpdateRestart()
    {
        var updates = _updates;
        Restart.IsVisible = updates.Version is not null;
        Restart.IsEnabled = updates.CanRestart;
        var tip = updates.CanRestart
            ? $"Restart fex to install version {updates.Version}"
            : $"Version {updates.Version} can be installed when the running file or git operation has ended";
        ToolTip.SetTip(Restart, tip);
        AutomationProperties.SetHelpText(Restart, tip);
        UpdateTexts();
    }

    private void UpdateGit()
    {
        var state = _window.Repository.State;
        var options = _settings.Current.StatusBar;
        var (hasBranch, hasRemotes) = (options.IsBranchInCommandBar, options.AreRemotesInCommandBar);
        var isVisible = state is not null && (hasBranch || hasRemotes);
        if ((_git.IsVisible, Branch.IsVisible, Fetch.IsVisible) != (isVisible, hasBranch, hasRemotes))
        {
            _git.IsVisible = isVisible;
            Branch.IsVisible = hasBranch;
            Fetch.IsVisible = Pull.IsVisible = Push.IsVisible = hasRemotes;
            UpdateTexts();
        }

        if (state is null)
            return;
        var git = _window.Git;
        (Fetch.IsEnabled, Pull.IsEnabled, Push.IsEnabled) = (git.CanFetch, git.CanPull, git.CanPush);
        string name;
        if (state.Head is not { } head || state.Refusal is not null)
        {
            (_branchName.Text, _branchCounts.Text, name) = ("Git", "refused", "Git does not open this repository");
        }
        else
        {
            _branchName.Text = head.Name;
            _branchCounts.Text = head.Branch is null
                ? "no branch"
                : string.Join(' ', new[] { head.Ahead > 0 ? $"\u2191{head.Ahead}" : "", head.Behind > 0 ? $"\u2193{head.Behind}" : "" }.Where(t => t.Length > 0));
            name = head.Branch is null
                ? $"Commit {head.Name}, no branch"
                : $"Branch {head.Branch}" + (head.Ahead > 0 ? $", {head.Ahead} ahead" : "") + (head.Behind > 0 ? $", {head.Behind} behind" : "");
        }

        _branchCounts.IsVisible = _branchCounts.Text.Length > 0;
        AutomationProperties.SetName(Branch, name);
        ToolTip.SetTip(Branch, name);
    }

    /// <param name="at">What was clicked.</param>
    internal void ShowBranchMenu(Control at, PlacementMode placement)
    {
        if (_window.Repository.State is not { } state)
            return;
        if (state.Refusal is { } refusal)
        {
            _window.Tabs.Active?.ShowError(refusal);
            return;
        }

        var menu = new BranchMenu(state, _window.Git, _settings);
        var flyout = new Flyout { Placement = placement, Content = menu };
        menu.Finished += flyout.Hide;
        flyout.Opened += (_, _) => menu.Filter.Focus();
        flyout.Closed += (_, _) => OpenMenu = null;
        OpenMenu = menu;
        flyout.ShowAt(at);
    }

    public void Update(TabViewModel tab, FileCommands files)
    {
        UpdateGit();
        UpdatePrograms(tab);
        _new.IsEnabled = _paste.IsEnabled = files.CanPaste;
        _copy.IsEnabled = tab.Selection.Count > 0;
        _cut.IsEnabled = _rename.IsEnabled = _delete.IsEnabled = files.CanChangeSelected;
    }

    private void UpdatePrograms(TabViewModel tab)
    {
        var (editor, console) = (_programs.Editor, _programs.Console);
        var isFolder = tab.Location is FolderLocation;
        ShowProgram(Editor, editor, "\uE943", isFolder);
        PowerShell.IsEnabled = isFolder && console is not null;
        var isShown = (ClaudeCode.IsVisible, Sessions.IsVisible);
        ShowProgram(ClaudeCode, console?.ClaudeCode, "\uE99A", isFolder);
        Sessions.IsVisible = ClaudeCode.IsVisible && _window.Claude.IsAvailable;
        if ((ClaudeCode.IsVisible, Sessions.IsVisible) != isShown)
            UpdateTexts();
    }

    /// <summary>Gives a button the icon of its program, and hides it if there is none.</summary>
    private void ShowProgram(Button button, string? program, string fallback, bool isEnabled)
    {
        if (program is not null && !Equals(button.Tag, program))
        {
            button.Tag = program;
            var item = new FolderItem(Path.GetFileName(program), program, FileAttributes.Normal, 0, default);
            button.Content = item.Extension == ".exe" ? new ItemIcon(_images, item) { Fallback = fallback } : Ui.Glyph(fallback);
        }

        button.IsVisible = program is not null;
        button.IsEnabled = isEnabled;

        // The style for disabled buttons only reaches text.
        button.Opacity = isEnabled ? 1 : 0.4;
    }

    private static Border Separator() =>
        new Border { Width = 1, Height = 22, Margin = new Thickness(4, 0) }.Themed(BackgroundProperty, "Line");

    private Button Command(string glyph, string name, AppCommand command, string? text = null)
    {
        var button = Ui.IconButton(glyph, name, () => _window.Execute(command));
        if (text is not null)
            AddText(button, glyph, text);
        return button;
    }

    private static void AddText(Button button, string glyph, string text)
    {
        button.Width = double.NaN;
        button.Padding = new Thickness(10, 0);
        button.VerticalAlignment = VerticalAlignment.Center;
        button.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { Ui.Glyph(glyph), new TextBlock { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center } },
        };
    }

    private Button Menu(string glyph, string name, Func<IEnumerable<Control>> items)
    {
        var button = Ui.IconButton(glyph, name);
        AddText(button, glyph, name);
        button.Click += (_, _) =>
        {
            // Built when opened, so that the marks show the current state.
            var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
            foreach (var item in items())
                menu.Items.Add(item);
            menu.ShowAt(button);
        };
        return button;
    }

    private IEnumerable<Control> SortItems()
    {
        if (_window.Tabs.Active is not { } tab)
            yield break;
        foreach (var column in Enum.GetValues<SortColumn>())
        {
            yield return Choice(DetailsColumns.Title(column), tab.View.SortColumn == column,
                () => tab.SetView(tab.View with { SortColumn = column }));
        }

        yield return new Separator();
        yield return Choice("Ascending", !tab.View.Descending, () => tab.SetView(tab.View with { Descending = false }));
        yield return Choice("Descending", tab.View.Descending, () => tab.SetView(tab.View with { Descending = true }));
    }

    private IEnumerable<Control> ViewItems()
    {
        if (_window.Tabs.Active is not { } tab)
            yield break;
        (FolderViewMode Mode, string Text)[] modes =
        [
            (FolderViewMode.ExtraLargeIcons, "Extra large icons"),
            (FolderViewMode.LargeIcons, "Large icons"),
            (FolderViewMode.MediumIcons, "Medium icons"),
            (FolderViewMode.SmallIcons, "Small icons"),
            (FolderViewMode.List, "List"),
            (FolderViewMode.Details, "Details"),
            (FolderViewMode.Tiles, "Tiles"),
        ];
        foreach (var (mode, text) in modes)
            yield return Choice(text, tab.View.Mode == mode, () => tab.SetMode(mode));

        yield return new Separator();
        var settings = _settings.Current;
        yield return Choice("File name extensions", settings.ShowExtensions,
            () => _settings.Update(s => s with { ShowExtensions = !s.ShowExtensions }));
        yield return Choice("Hidden items", settings.ShowHiddenItems,
            () => _settings.Update(s => s with { ShowHiddenItems = !s.ShowHiddenItems }));
        if (tab.Location is FolderLocation folder)
        {
            yield return new Separator();
            yield return Choice("Pinned to Quick access", _settings.Pins.Contains(folder), () => _window.TogglePin(folder));
        }
    }

    private static MenuItem Choice(string text, bool isChecked, Action action)
    {
        var item = new MenuItem { Header = text, ToggleType = MenuItemToggleType.CheckBox, IsChecked = isChecked };
        item.Click += (_, _) => action();
        return item;
    }
}
