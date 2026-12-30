using Avalonia;
using Avalonia.Input.Platform;
using Fex.App.Programs;
using Fex.App.Tabs;
using Fex.App.Windows;
using Fex.Core.ContextMenu;
using Fex.Core.Files;
using Fex.Core.Git;
using Fex.Core.Navigation;
using Fex.Core.Settings;

namespace Fex.App.Files;

/// <summary>What one window can do with the files of its active tab.</summary>
public sealed class FileCommands(
    FilesFeature filesFeature, ProgramsFeature programsFeature, SettingsStore settings, TabOpener opener, ExplorerWindow window, FileListView list)
{
    private int _menuRequests;
    private bool _isStartingScript;

    private TabViewModel? Tab => window.Tabs.Active;

    private IReadOnlyList<FolderItem> Selected => Tab?.Selection.Selected ?? [];

    /// <summary>The folder commands such as Paste work in. Null for This PC and Quick access.</summary>
    public FolderLocation? Folder => Tab?.Location as FolderLocation;

    /// <summary>Drives and pinned folders can be opened, but not changed from here.</summary>
    public bool CanChangeSelected => Folder is not null && Selected.Count > 0;

    public bool CanPaste => Folder is not null;

    public void Open()
    {
        if (Tab is not { } tab)
            return;
        var items = Selected;
        var folders = items.Where(i => i.IsFolder).ToList();
        foreach (var file in items.Where(i => !i.IsFolder))
            _ = OpenFile(tab, file);

        // One folder opens here. Several open in new tabs, except for the first.
        if (folders.Count > 0)
            tab.Navigate(LocationParser.FromPath(folders[0].Path));
        foreach (var folder in folders.Skip(1))
            window.Tabs.Add(opener.Open(LocationParser.FromPath(folder.Path)), activate: false);
    }

    private async Task OpenFile(TabViewModel tab, FolderItem file)
    {
        if (await programsFeature.Launcher.Open(file.Path) is { } error)
            tab.ShowError($"'{file.Name}' could not be opened. {error}");
    }

    /// <summary>Opens the shown folder, whatever is selected in it.</summary>
    public async Task OpenInEditor()
    {
        if (Tab is not { } tab || Folder is not { } folder || programsFeature.Search.Editor is not { } program)
            return;
        if (await programsFeature.Editor.Open(program, folder.Path) is { } error)
            tab.ShowError($"'{folder.DisplayName}' could not be opened in VS Code. {error}");
    }

    /// <summary>Opens the shown folder, whatever is selected in it.</summary>
    public async Task OpenPowerShell()
    {
        if (Tab is not { } tab || Folder is not { } folder || programsFeature.Search.Console is not { } programs)
            return;
        if (await programsFeature.Terminal.OpenPowerShell(programs, folder.Path) is { } error)
            tab.ShowError($"'{folder.DisplayName}' could not be opened in PowerShell. {error}");
    }

    public async Task StartClaudeCode()
    {
        if (Tab is not { } tab || Folder is not { } folder || programsFeature.Search.Console is not { ClaudeCode: not null } programs)
            return;
        if (await programsFeature.Terminal.StartClaudeCode(programs, folder.Path) is { } error)
            tab.ShowError($"Claude Code could not be started in '{folder.DisplayName}'. {error}");
    }

    /// <param name="path">The script the user sees, which may no longer be the selected file.</param>
    public async Task RunScript(string path)
    {
        // Both clicks of a double-click count as clicks on the button.
        if (Tab is not { } tab || programsFeature.Search.Console is not { } programs || _isStartingScript)
            return;
        _isStartingScript = true;
        try
        {
            var name = Path.GetFileName(path);
            if (await programsFeature.Terminal.IsDownloaded(path)
                && await window.AskForChoice(
                    $"Run {name}?", ["Windows has marked this script as downloaded from the internet. Only run it if you trust where it comes from.", path],
                    ["Don't run", "Run it"]) != 1)
                return;
            if (await programsFeature.Terminal.Run(programs, path) is { } error)
                tab.ShowError($"'{name}' could not be run. {error}");
            await Task.Delay(500);
        }
        finally
        {
            _isStartingScript = false;
        }
    }

    public void Rename()
    {
        if (Tab is not { } tab || !CanChangeSelected)
            return;
        var items = Selected;
        var edited = items.FirstOrDefault(i => i.Name == tab.Selection.Focused) ?? items[0];
        list.BeginRename(edited, name => _ = Rename(tab, items, edited, name));
    }

    private async Task Rename(TabViewModel tab, IReadOnlyList<FolderItem> items, FolderItem edited, string name)
    {
        if (FileNames.FindProblem(name) is { } problem)
        {
            tab.ShowError(problem);
            return;
        }

        if (!edited.IsFolder && !string.Equals(Path.GetExtension(name), Path.GetExtension(edited.Name), StringComparison.OrdinalIgnoreCase))
        {
            // For several items, only the name counts and each keeps its extension.
            if (items.Count == 1 && !await window.Ask(
                "Rename", "If you change a file name extension, the file might become unusable. Do you want to change it?", "Yes", "No"))
                return;
        }

        var folder = Path.GetDirectoryName(edited.Path)!;
        bool IsTaken(string n) => Path.Exists(Path.Combine(folder, n));
        if (items.Count > 1)
        {
            var common = edited.IsFolder ? name : Path.GetFileNameWithoutExtension(name);
            await Run(tab, new FileOperationRequest(await Task.Run(() => FileNames.RenameAll(items, common, IsTaken))));
            return;
        }

        // Windows would only report "The parameter is incorrect". A different case of the same name is no conflict.
        if (!name.Equals(edited.Name, StringComparison.OrdinalIgnoreCase) && await Task.Run(() => IsTaken(name)))
        {
            var extension = edited.IsFolder ? "" : Path.GetExtension(name);
            var free = await Task.Run(() => FileNames.FirstFree(name[..^extension.Length], IsTaken, extension));
            if (!await window.Ask("Rename", $"There is already an item named '{name}' here. Do you want to use the name '{free}' instead?", "Yes", "No"))
                return;
            name = free;
        }

        await Run(tab, new FileOperationRequest([new FileStep(FileStepKind.Rename, edited.Path, Name: name)]));
    }

    public async Task CreateFolder()
    {
        if (Tab is not { } tab || Folder is not { } folder)
            return;

        // Checked on the disk, because hidden or filtered items also take up names.
        var name = await Task.Run(() => FileNames.FirstFree("New folder", n => Path.Exists(Path.Combine(folder.Path, n))));
        var result = await Run(tab, new FileOperationRequest([new FileStep(FileStepKind.CreateFolder, folder.Path, Name: name)]));
        if (result.Steps is [{ Succeeded: true, Result: { } path }])
            RenameWhenPresent(tab, Path.GetFileName(path));
    }

    /// <summary>Starts renaming an item as soon as the list shows it.</summary>
    private void RenameWhenPresent(TabViewModel tab, string name)
    {
        var location = tab.Location;
        var giveUp = Environment.TickCount64 + 5000;
        tab.SetFilter("");
        tab.Selection.SelectWhenPresent([name]);
        TryRename(default);

        void TryRename(ItemsChange change)
        {
            tab.ItemsChanged -= TryRename;
            if (Tab != tab || !tab.Location.Equals(location) || Environment.TickCount64 > giveUp)
                return;
            if (tab.Selection.IndexOf(name) >= 0 && tab.Selection.SelectedNames is [var selected] && selected == name)
                Rename();
            else
                tab.ItemsChanged += TryRename;
        }
    }

    public void Copy() => SetClipboard(cut: false);

    public void Cut() => SetClipboard(cut: true);

    private void SetClipboard(bool cut)
    {
        // Drives and pinned folders can be copied too, but cutting them would move the real folder away.
        if (Selected.Count == 0 || (cut && !CanChangeSelected))
            return;
        try
        {
            filesFeature.Clipboard.Set([.. Selected.Select(i => i.Path)], cut);
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException)
        {
            Tab?.ShowError(e.Message);
        }

        window.ShowCutItems();
    }

    public async Task Paste()
    {
        if (Tab is not { } tab)
            return;
        if (filesFeature.Clipboard.Get() is not { Paths.Count: > 0 } files)
        {
            // The address of a repository is the only text that means something here.
            if (window.Clipboard is { } clipboard && GitAddress.TryParse(await clipboard.TryGetTextAsync(), out var address))
                await window.Git.Use(address);
            return;
        }

        if (Folder is not { } folder)
            return;
        var result = await Transfer(tab, files.Paths, folder, files.IsCut);

        // Like Explorer, cut files can be pasted only once.
        if (files.IsCut && !result.Aborted)
        {
            filesFeature.Clipboard.Clear();
            window.ShowCutItems();
        }
    }

    public Task<FileOperationResult> Transfer(TabViewModel tab, IReadOnlyList<string> paths, FolderLocation target, bool move)
    {
        // Moving a file into its own folder changes nothing.
        var elsewhere = move
            ? [.. paths.Where(p => !string.Equals(Path.GetDirectoryName(p), target.Path, StringComparison.OrdinalIgnoreCase))]
            : paths;
        return elsewhere.Count == 0
            ? Task.FromResult(new FileOperationResult([], false, null))
            : Run(tab, FileNames.Transfer(elsewhere, target, move));
    }

    public async Task Delete(bool permanently)
    {
        if (Tab is { } tab && CanChangeSelected)
        {
            await Run(tab, new FileOperationRequest(
                [.. Selected.Select(i => new FileStep(FileStepKind.Delete, i.Path))],
                permanently ? FileOperationOptions.Permanent : FileOperationOptions.None));
        }
    }

    public async Task Undo()
    {
        if (Tab is not { } tab)
            return;
        var names = ShowResultsOf(tab, out var select);
        var result = await filesFeature.Operations.Undo();
        Finish(tab, result, names, select);
    }

    public async Task CopyAsPath()
    {
        if (Selected.Count > 0 && window.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(string.Join(Environment.NewLine, Selected.Select(i => $"\"{i.Path}\"")));
    }

    public async Task ShowProperties()
    {
        IReadOnlyList<string> paths = Selected.Count > 0 ? [.. Selected.Select(i => i.Path)] : Folder is { } f ? [f.Path] : [];
        if (paths.Count == 0)
            return;
        try
        {
            await programsFeature.Launcher.ShowProperties(paths, window.Handle);
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException or TimeoutException)
        {
            Tab?.ShowError($"The properties could not be shown. {e.Message}");
        }
    }

    /// <param name="at">Where to show the menu. At the pointer if null.</param>
    public async Task ShowMenu(bool background, bool extended, PixelPoint? at = null)
    {
        if (Tab is not { } tab)
            return;
        ShellMenuCommand command;
        (int, int)? position = at is { } point ? (point.X, point.Y) : null;
        var folders = FoldersToPin(background);
        var pin = folders.Count == 0 ? PinEntry.None
            : folders.All(settings.Pins.Contains) ? PinEntry.Unpin
            : PinEntry.Pin;
        IReadOnlySet<string> before = new HashSet<string>();
        var (number, location) = (++_menuRequests, tab.Location);
        IReadOnlyList<string> selected = [.. Selected.Select(i => i.Path)];
        var request = new MenuRequest(window.Handle, extended, pin, position, () =>
            number == _menuRequests && Tab == tab && tab.Location == location && Selected.Select(i => i.Path).SequenceEqual(selected));
        try
        {
            if (!background && selected.Count > 0)
            {
                command = await filesFeature.Menu.ShowForItems(selected, request);
            }
            else if (Folder is { } folder)
            {
                before = tab.Items.Select(i => i.Name).ToHashSet(StringComparer.Ordinal);
                command = await filesFeature.Menu.ShowForBackground(folder, request);
            }
            else
            {
                return;
            }
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException or InvalidCastException or TimeoutException)
        {
            tab.ShowError($"The menu could not be used. {e.Message}");
            return;
        }

        switch (command)
        {
            case ShellMenuCommand.Open:
                Open();
                break;
            case ShellMenuCommand.Rename:
                Rename();
                break;
            case ShellMenuCommand.Cut:
                Cut();
                break;
            case ShellMenuCommand.Copy:
                Copy();
                break;
            case ShellMenuCommand.Paste:
                await Paste();
                break;
            case ShellMenuCommand.Delete:
                await Delete(permanently: extended);
                break;
            case ShellMenuCommand.New:
                RenameNextNew(tab, before);
                break;
            case ShellMenuCommand.Pin when pin == PinEntry.Unpin:
                settings.Unpin(folders);
                break;
            case ShellMenuCommand.Pin:
                settings.Pin(folders);
                break;
        }
    }

    /// <summary>The folders the menu is for. Empty if there is a file among them, because files cannot be pinned.</summary>
    private IReadOnlyList<FolderLocation> FoldersToPin(bool background)
    {
        if (background || Selected.Count == 0)
            return Folder is { } folder ? [folder] : [];
        return Selected.All(i => i.IsFolder)
            ? [.. Selected.Select(i => LocationParser.FromPath(i.Path)).OfType<FolderLocation>()]
            : [];
    }

    /// <summary>Windows creates the item itself and does not say what it is called, so the first new one is taken.</summary>
    private void RenameNextNew(TabViewModel tab, IReadOnlySet<string> before)
    {
        var location = tab.Location;
        var giveUp = Environment.TickCount64 + 5000;
        Look(default);

        void Look(ItemsChange change)
        {
            tab.ItemsChanged -= Look;
            if (!tab.Location.Equals(location) || Environment.TickCount64 > giveUp)
                return;
            if (tab.Items.FirstOrDefault(i => !before.Contains(i.Name)) is { } created)
                RenameWhenPresent(tab, created.Name);
            else
                tab.ItemsChanged += Look;
        }
    }

    private async Task<FileOperationResult> Run(TabViewModel tab, FileOperationRequest request)
    {
        var names = ShowResultsOf(tab, out var select);
        var result = await filesFeature.Operations.Run(request);
        Finish(tab, result, names, select);
        return result;
    }

    /// <summary>Notes the state before an operation, because results are only selected if the user has not moved on.</summary>
    private static IReadOnlyList<string> ShowResultsOf(TabViewModel tab, out Location location)
    {
        location = tab.Location;
        return tab.Selection.SelectedNames;
    }

    private static void Finish(TabViewModel tab, FileOperationResult result, IReadOnlyList<string> selectedBefore, Location location)
    {
        if (result.Error is not null)
            tab.ShowError(result.Error);
        if (!tab.Location.Equals(location) || location is not FolderLocation folder)
            return;

        var created = result.Steps
            .Where(s => s is { Succeeded: true, Result: not null })
            .Where(s => string.Equals(Path.GetDirectoryName(s.Result), folder.Path, StringComparison.OrdinalIgnoreCase))
            .Select(s => Path.GetFileName(s.Result!))
            .ToList();

        // The list may already have followed a rename or a deletion. Only a new choice of the user counts as moving on.
        var renamed = result.Steps.Where(s => s is { Kind: FileStepKind.Rename, Succeeded: true })
            .ToDictionary(s => Path.GetFileName(s.Source), s => Path.GetFileName(s.Result!), StringComparer.Ordinal);
        var expected = selectedBefore.Concat(selectedBefore.Select(n => renamed.GetValueOrDefault(n, n))).ToHashSet(StringComparer.Ordinal);
        if (created.Count > 0 && tab.Selection.SelectedNames.All(expected.Contains))
            tab.Selection.SelectWhenPresent(created);
    }
}
