using Akka.Actor;
using Fex.App.Files;
using Fex.App.Git;
using Fex.App.Programs;
using Fex.App.Updates;
using Fex.App.Windows;
using Fex.Core.ContextMenu;
using Fex.Core.Files;
using Fex.Core.Git;
using Fex.Core.Navigation;
using Fex.Core.Previews;
using Fex.Core.Programs;
using Fex.Core.Sessions;
using Fex.Core.Settings;
using Fex.Core.Tabs;
using Fex.Previews.BuiltIn;
using Fex.Windows.ContextMenu;
using Fex.Windows.Files;
using Fex.Windows.Programs;
using Fex.Windows.Settings;

namespace Fex.App.Startup;

/// <summary>Windows features the app uses. Tests replace those that would leave traces outside of a test.</summary>
/// <param name="ExplorerKey">Null if this copy is not installed and so cannot have the shortcut.</param>
public sealed record ShellServices(
    IShellImages Images,
    IShellLauncher Launcher,
    IShellMenu Menu,
    IFileClipboard Clipboard,
    IFileDragSource DragSource,
    IFileOperationRunner Operations,
    IFileTypeNames TypeNames,
    IExternalEditor Editor,
    IComparer<string> NameComparer,
    IExplorerKey? ExplorerKey,
    ITerminal Terminal)
{
    public static ShellServices ForWindows(bool isInstalled)
    {
        var menu = new ShellMenu();
        var transfer = new FileTransfer();
        return new ShellServices(
            new ShellImages(), menu, menu, transfer, transfer, new FileOperationRunner(), new ShellTypeNames(), new VsCode(), new ExplorerNameComparer(),
            isInstalled ? new ExplorerKey() : null, new Terminal());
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
    /// <param name="folder">Where the open windows and profile pictures are remembered.</param>
    /// <param name="defaults">Folders Quick access starts with.</param>
    /// <param name="gitEnvironment">Replaces variables for git. For tests.</param>
    /// <param name="web">Replaces the connection to Gravatar. For tests.</param>
    /// <param name="updater">Null if this copy is not to be updated.</param>
    /// <param name="time">Replaces the clock for updates. For tests.</param>
    public AppServices(
        ShellServices shell, SettingsStore settings, string folder, DefaultPins defaults, Action<Action> post,
        Func<IFolderReader, IFolderReader>? wrapReader = null, IReadOnlyDictionary<string, string?>? gitEnvironment = null, HttpMessageHandler? web = null,
        IUpdater? updater = null, TimeProvider? time = null)
    {
        Shell = shell;
        Settings = settings;
        Defaults = defaults;
        Post = post;

        _system = ActorSystem.Create("fex", "akka.stdout-loglevel = WARNING\nakka.loglevel = WARNING");
        var drives = new SystemDrives();
        _reader = new LocationReader(new DiskFolderReader(), drives, settings, defaults);
        _reader = wrapReader?.Invoke(_reader) ?? _reader;
        _arranger = new ItemArranger(shell.NameComparer, shell.TypeNames);
        _tabs = new TabService(_system, new TabServices(
            _reader, _arranger, _threads, drives, settings, location => settings.ViewOf(location).Sort));
        Operations = new TrackedFileOperations(new FileOperations(_system, shell.Operations), Work);
        Programs = new ProgramSearch(shell.Editor, shell.Terminal, post);
        Images = new ImageCache(shell.Images, post);
        PreviewPlugins.Add(new TextPreviewPlugin());
        PreviewPlugins.Add(new ImagePreviewPlugin());
        PreviewPlugins.Add(new SvgPreviewPlugin());
        PreviewPlugins.Add(new MarkdownPreviewPlugin());
        Previews = new PreviewService(_system, PreviewPlugins, PreviewLimits.Default);
        Repositories = new RepositoryService(_system, _threads, Path.Combine(folder, "git"), settings.AreHooksApproved, gitEnvironment);
        Clones = new Clones(Repositories, Work, post);
        Portraits = new Portraits(
            () => new Avatars(Path.Combine(folder, "avatars"), web ?? Avatars.Web(), TimeProvider.System), settings, post);
        Windows = new WindowManager(this);
        Session = new SessionStore(folder, Windows.Capture, post);
        Updates = new AppUpdates(updater, Work, time ?? TimeProvider.System, post);
        Updates.Restarting += Session.Freeze;
        Windows.LastClosed += Updates.OnLastWindowClosed;
    }

    public ShellServices Shell { get; }

    public SettingsStore Settings { get; }

    public DefaultPins Defaults { get; }

    public Action<Action> Post { get; }

    public IFileOperations Operations { get; }

    public RunningWork Work { get; } = new();

    public AppUpdates Updates { get; }

    public ProgramSearch Programs { get; }

    public ImageCache Images { get; }

    public PreviewRegistry PreviewPlugins { get; } = new();

    public PreviewService Previews { get; }

    public RepositoryService Repositories { get; }

    public Clones Clones { get; }

    public Portraits Portraits { get; }

    public WindowManager Windows { get; }

    public SessionStore Session { get; }

    /// <param name="isRestored">The tab opens its folder when it is first shown.</param>
    public Tabs.TabViewModel OpenTab(Location location, bool isRestored = false)
    {
        var tab = new Tabs.TabViewModel(_tabs, Settings, location, Post, isRestored);
        tab.StateChanged += () =>
        {
            if (tab.Location.Equals(location))
                return;
            location = tab.Location;
            Session.SaveSoon();
        };
        return tab;
    }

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
        Updates.Dispose();
        Session.Dispose();
        Portraits.Dispose();
        Clones.Dispose();
        _system.Dispose();
        Settings.Dispose();
    }
}
