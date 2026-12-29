using Akka.Actor;
using Fex.App.Windows;
using Fex.Core.Folders;
using Fex.Core.Locations;
using Fex.Core.Operations;
using Fex.Core.Previews;
using Fex.Core.Settings;
using Fex.Core.Shell;
using Fex.Core.Tabs;
using Fex.Previews.BuiltIn;
using Fex.Windows;

namespace Fex.App.Services;

/// <summary>Windows features the app uses. Tests replace those that would leave traces outside of a test.</summary>
public sealed record ShellServices(
    IShellImages Images,
    IShellLauncher Launcher,
    IShellMenu Menu,
    IFileClipboard Clipboard,
    IFileDragSource DragSource,
    IFileOperationRunner Operations,
    IFileTypeNames TypeNames,
    IComparer<string> NameComparer)
{
    public static ShellServices ForWindows()
    {
        var menu = new ShellMenu();
        var transfer = new FileTransfer();
        return new ShellServices(
            new ShellImages(), menu, menu, transfer, transfer, new FileOperationRunner(), new ShellTypeNames(), new ExplorerNameComparer());
    }
}

/// <summary>Everything all windows of the app share.</summary>
public sealed class AppServices : IDisposable
{
    private readonly ActorSystem _system;
    private readonly DeviceThreads _threads = new();
    private readonly IFolderReader _reader;
    private readonly ItemArranger _arranger;
    private readonly TabService _tabs;

    /// <param name="post">Runs an action on the UI thread.</param>
    /// <param name="wrapReader">Lets tests delay reading a folder.</param>
    public AppServices(
        ShellServices shell, SettingsStore settings, Action<Action> post, Func<IFolderReader, IFolderReader>? wrapReader = null)
    {
        Shell = shell;
        Settings = settings;
        Post = post;

        _system = ActorSystem.Create("fex", "akka.stdout-loglevel = WARNING\nakka.loglevel = WARNING");
        var drives = new SystemDrives();
        _reader = new LocationReader(new DiskFolderReader(), drives, settings);
        _reader = wrapReader?.Invoke(_reader) ?? _reader;
        _arranger = new ItemArranger(shell.NameComparer, shell.TypeNames);
        _tabs = new TabService(_system, new TabServices(
            _reader, _arranger, _threads, drives, settings, location => settings.ViewOf(location).Sort));
        Operations = new FileOperations(_system, shell.Operations);
        Images = new ImageCache(shell.Images, post);
        PreviewPlugins.Add(new TextPreviewPlugin());
        PreviewPlugins.Add(new ImagePreviewPlugin());
        Previews = new PreviewService(_system, PreviewPlugins, PreviewLimits.Default);
        Windows = new WindowManager(this);
    }

    public ShellServices Shell { get; }

    public SettingsStore Settings { get; }

    public Action<Action> Post { get; }

    public IFileOperations Operations { get; }

    public ImageCache Images { get; }

    public PreviewRegistry PreviewPlugins { get; } = new();

    public PreviewService Previews { get; }

    public WindowManager Windows { get; }

    public Tabs.TabViewModel OpenTab(Location location) => new(_tabs, Settings, location, Post);

    /// <summary>Subfolders for menus and the folder tree, in the usual order.</summary>
    public Task<IReadOnlyList<FolderItem>> ReadSubfolders(Location location) => _threads.Run(location, () =>
    {
        var showHidden = Settings.Current.ShowHiddenItems;
        var folders = _reader.Read(location, CancellationToken.None).SelectMany(b => b).Where(i => i.IsFolder)
            .GroupBy(i => i.Name).Select(g => g.Last());
        return (IReadOnlyList<FolderItem>)_arranger.Arrange(folders, Arrangement.Default with { ShowHidden = showHidden });
    });

    public void Dispose()
    {
        _system.Dispose();
        Settings.Dispose();
    }
}
