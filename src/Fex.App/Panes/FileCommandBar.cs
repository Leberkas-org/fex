using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Fex.App.Files;
using Fex.App.Tabs;
using Fex.App.Windows;
using Fex.Core.Folders;
using Fex.Core.Locations;
using Fex.Core.Settings;

namespace Fex.App.Panes;

/// <summary>The row of commands above the file list.</summary>
public sealed class FileCommandBar : Border
{
    private readonly ExplorerWindow _window;
    private readonly SettingsStore _settings;
    private readonly Button _new, _cut, _copy, _paste, _rename, _delete;

    public FileCommandBar(ExplorerWindow window, SettingsStore settings)
    {
        _window = window;
        _settings = settings;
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
        DockPanel.SetDock(preview, Dock.Right);

        Child = new DockPanel
        {
            Children =
            {
                preview,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 4,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { _new, Separator(), _cut, _copy, _paste, _rename, _delete, Separator(), sort, view },
                },
            },
        };
    }

    public void Update(TabViewModel tab, FileCommands files)
    {
        _new.IsEnabled = _paste.IsEnabled = files.CanPaste;
        _copy.IsEnabled = tab.Selection.Count > 0;
        _cut.IsEnabled = _rename.IsEnabled = _delete.IsEnabled = files.CanChangeSelected;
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
