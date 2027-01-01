using Avalonia.Headless;
using Avalonia.Threading;
using Fex.App.Startup;
using Fex.App.Tabs;
using Fex.App.Updates;
using Fex.App.Windows;
using Fex.Core.Claude;
using Fex.Core.ContextMenu;
using Fex.Core.Files;
using Fex.Core.Git;
using Fex.Core.Navigation;
using Fex.Core.Programs;
using Fex.Core.Settings;
using Fex.Core.StatusBar;
using Fex.Core.Tests;
using Fex.Core.Tests.Git;
using Fex.Core.Tests.JumpList;
using Fex.Windows.Files;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Servus.Application.Startup;

namespace Fex.App.Tests;

/// <summary>
/// The whole app on a temporary folder, with real file operations inside of that folder only and nothing else that would
/// reach the user: no menus, no started programs, and a clipboard of its own.
/// </summary>
public sealed class TestShell : IDisposable, IShellLauncher, IShellMenu, IFileClipboard, IFileDragSource, IFileOperationRunner,
    IExternalEditor, ITerminal, IClaudeCode
{
    private readonly TempFolder _settingsFolder = new();
    private readonly TestAreaGuard _runner;
    private readonly List<RunningApp> _earlier = [];
    private readonly GitSandbox _git = new();
    private ClipboardFiles? _clipboard;
    private bool _isOwn;

    public TestShell()
    {
        _runner = new TestAreaGuard(Temp.Path, new FileOperationRunner());
        Services = Start();
    }

    private RunningApp Start() => new(AppHost.Start(
        new DataFolder(_settingsFolder.Path), updater: null, JumpList, action => Dispatcher.UIThread.Post(action), new StandIns(this)));

    /// <summary>Takes the place of everything that would leave traces outside of the test.</summary>
    private sealed class StandIns(TestShell shell) : IServiceSetupContainer
    {
        public void SetupServices(IServiceCollection services, IConfiguration configuration)
        {
            shell.Registered = [.. services];
            services.AddSingleton<IShellLauncher>(shell);
            services.AddSingleton<IShellMenu>(shell);
            services.AddSingleton<IFileClipboard>(shell);
            services.AddSingleton<IFileDragSource>(shell);
            services.AddSingleton<IFileOperationRunner>(shell);
            services.AddSingleton<IExternalEditor>(shell);
            services.AddSingleton<ITerminal>(shell);
            services.AddSingleton<IClaudeCode>(shell);
            if (shell.Updater is not null)
                services.AddSingleton(shell.Updater);
            services.AddSingleton<TimeProvider>(shell.Clock);
            services.AddSingleton<ReadDriveSpace>(_ => root => shell.Space);
            services.AddSingleton(shell.Defaults);
            services.AddSingleton(_ => new SettingsStore(shell._settingsFolder.Path, () => [shell.Temp.Path]));
            services.AddSingleton<IFolderReader>(p => shell.Reader = new GatedReader(p.GetRequiredService<LocationReader>()));
            services.AddSingleton(_ => new GitRunner(Path.Combine(shell._settingsFolder.Path, "git"), shell._git.Environment));
            services.AddSingleton<Func<IAvatars>>(
                () => new Avatars(Path.Combine(shell._settingsFolder.Path, "avatars"), shell.Web, TimeProvider.System));
        }
    }

    /// <summary>What the setup containers of the app have registered.</summary>
    internal IReadOnlyList<ServiceDescriptor> Registered { get; private set; } = [];

    /// <summary>The app ends and starts again, but opens no window yet.</summary>
    /// <param name="crash">The first one gets no chance to save anything.</param>
    public void Restart(bool crash = false)
    {
        if (crash)
            _earlier.Add(Services);
        else
            Services.Dispose();
        Services = Start();
    }

    public string SessionFile => System.IO.Path.Combine(_settingsFolder.Path, "session.json");

    public TempFolder Temp { get; } = new();

    /// <summary>Repositories of the test. They lie in a folder of their own.</summary>
    public GitSandbox Git => _git;

    /// <summary>Takes the place of Gravatar.</summary>
    public WebStandIn Web { get; } = new();

    /// <summary>Takes the place of the releases on GitHub. Counts after a restart, and only once the search was started.</summary>
    public IUpdater? Updater { get; set; }

    /// <summary>The time for searching updates. It stands still.</summary>
    public ManualClock Clock { get; } = new();

    /// <summary>What every drive has.</summary>
    public volatile DriveSpace? Space = new(442L << 30, 1863L << 30);

    /// <summary>The menu of the taskbar icon. Null for a copy that must not change it. Counts after a restart.</summary>
    public TestJumpList? JumpList { get; set; } = new();

    /// <summary>What is installed.</summary>
    public volatile ConsolePrograms Programs = new("powershell.exe");

    /// <summary>Paths of files with the mark of Windows.</summary>
    public HashSet<string> Downloaded { get; } = [];

    public string? TerminalError { get; set; }

    /// <summary>What was started, with its folder or script.</summary>
    public List<(string What, string Path)> Started { get; } = [];

    ConsolePrograms ITerminal.Find() => Programs;

    Task<string?> ITerminal.OpenPowerShell(ConsolePrograms programs, string folder) => StartIn("PowerShell", folder);

    Task<string?> ITerminal.StartClaudeCode(ConsolePrograms programs, string folder) => StartIn("Claude Code", folder);

    Task<string?> ITerminal.StartClaudeSession(ConsolePrograms programs, string folder) => StartIn("Claude session", folder);

    Task<string?> ITerminal.OpenClaudeSession(ConsolePrograms programs, string folder, string id) => StartIn($"Claude session {id}", folder);

    /// <summary>What Claude Code prints about its sessions. Null if it has no background sessions.</summary>
    public volatile string? ClaudeList;

    /// <summary>What a request waits for.</summary>
    public Task ClaudeDelay { get; set; } = Task.CompletedTask;

    public int ClaudeRequests;

    public List<string> ClaudeStopped { get; } = [];

    public string? ClaudeError { get; set; }

    async Task<string?> IClaudeCode.List(string program, CancellationToken cancel)
    {
        Interlocked.Increment(ref ClaudeRequests);
        await ClaudeDelay;
        return ClaudeList;
    }

    Task<string?> IClaudeCode.Stop(string program, string id)
    {
        ClaudeStopped.Add(id);
        return Task.FromResult(ClaudeError);
    }

    Task<string?> ITerminal.Run(ConsolePrograms programs, string script) => StartIn(programs.RunnerOf(script)!, script);

    Task<bool> ITerminal.IsDownloaded(string path) => Task.FromResult(Downloaded.Contains(path));

    private Task<string?> StartIn(string what, string path)
    {
        Started.Add((what, path));
        return Task.FromResult(TerminalError);
    }

    public RunningApp Services { get; private set; }

    public GatedReader Reader { get; private set; } = null!;

    /// <summary>Folders Quick access starts with. Changed ones count after a restart.</summary>
    public DefaultPins Defaults { get; set; } = DefaultPins.None;

    public List<string> Opened { get; } = [];

    /// <summary>Where VS Code is installed. Null if it is not.</summary>
    public volatile string? EditorProgram;

    /// <summary>What a search for it waits for.</summary>
    public ManualResetEventSlim? EditorGate { get; set; }

    public int EditorSearches;

    public string? EditorError { get; set; }

    public List<(string Program, string Folder)> EditorOpened { get; } = [];

    public List<FileOperationRequest> Requests { get; } = [];

    /// <summary>What file operations wait for before they begin.</summary>
    public Task OperationDelay { get; set; } = Task.CompletedTask;

    public List<IReadOnlyList<string>> Dragged { get; } = [];

    public IReadOnlyList<string>? Properties { get; private set; }

    /// <summary>What the user picks from the Windows menu.</summary>
    public ShellMenuCommand MenuChoice { get; set; }

    /// <summary>What the menu waits for before it appears.</summary>
    public Task MenuDelay { get; set; } = Task.CompletedTask;

    public IReadOnlyList<string>? MenuItems { get; private set; }

    /// <summary>The entry for Quick access in the last menu.</summary>
    public PinEntry MenuPin { get; private set; }

    /// <summary>Null if the last menu was shown at the pointer.</summary>
    public (int X, int Y)? MenuAt { get; private set; }

    public Action? OnBackgroundMenu { get; set; }

    public Location Folder => Temp.Location;

    public async Task<ExplorerWindow> Open(Location? location = null)
    {
        var window = Services.Windows.Open(location ?? Folder);
        await WaitFor(() => !window.Tabs.Active!.IsLoading && window.Tabs.Active.Items.Count >= 0);
        await Loaded(window.Tabs.Active!, location ?? Folder);
        return window;
    }

    public static Task Loaded(TabViewModel tab, Location location) =>
        WaitFor(() => tab.Location.Equals(location) && !tab.IsLoading);

    /// <summary>Lets the app work until something has happened.</summary>
    public static async Task WaitFor(Func<bool> condition, string? what = null)
    {
        var end = Environment.TickCount64 + 30_000;
        while (!condition())
        {
            Assert.True(Environment.TickCount64 < end, $"Did not happen in time: {what ?? "condition"}");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }

        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }

    public static Task ShowsItems(ExplorerWindow window, params string[] names) => WaitFor(
        () => window.Tabs.Active!.Items.Select(i => i.Name).SequenceEqual(names), string.Join(", ", names));

    public void Dispose()
    {
        Reader.Open();
        foreach (var services in _earlier.Append(Services))
        {
            foreach (var window in services.Windows.All.ToList())
                window.Close();
            services.Dispose();
        }

        _settingsFolder.Dispose();
        Temp.Dispose();
        _git.Dispose();
        Assert.Empty(_runner.Refused);
    }

    Task<string?> IShellLauncher.Open(string path)
    {
        Opened.Add(path);
        return Task.FromResult<string?>(null);
    }

    /// <summary>What the browser would show.</summary>
    public List<Uri> Websites { get; } = [];

    Task<string?> IShellLauncher.OpenWebsite(Uri address)
    {
        Websites.Add(address);
        return Task.FromResult<string?>(null);
    }

    string? IExternalEditor.Find()
    {
        Interlocked.Increment(ref EditorSearches);
        EditorGate?.Wait(TimeSpan.FromSeconds(20));
        return EditorProgram;
    }

    Task<string?> IExternalEditor.Open(string program, string folder)
    {
        EditorOpened.Add((program, folder));
        return Task.FromResult(EditorError);
    }

    Task IShellLauncher.ShowProperties(IReadOnlyList<string> paths, nint window)
    {
        Properties = paths;
        return Task.CompletedTask;
    }

    Task IShellMenu.Prepare() => Task.CompletedTask;

    async Task<ShellMenuCommand> IShellMenu.ShowForItems(IReadOnlyList<string> paths, MenuRequest request)
    {
        (MenuPin, MenuAt) = (request.Pin, request.At);
        MenuItems = paths;
        await MenuDelay;
        return request.StillWanted() ? MenuChoice : ShellMenuCommand.None;
    }

    async Task<ShellMenuCommand> IShellMenu.ShowForBackground(FolderLocation folder, MenuRequest request)
    {
        (MenuPin, MenuAt) = (request.Pin, request.At);
        MenuItems = [];
        OnBackgroundMenu?.Invoke();
        await MenuDelay;
        return request.StillWanted() ? MenuChoice : ShellMenuCommand.None;
    }

    void IFileClipboard.Set(IReadOnlyList<string> paths, bool cut) => (_clipboard, _isOwn) = (new(paths, cut), true);

    ClipboardFiles? IFileClipboard.Get() => _clipboard;

    bool IFileClipboard.IsOwn => _isOwn;

    void IFileClipboard.Clear() => (_clipboard, _isOwn) = (null, false);

    public void SetForeignClipboard(ClipboardFiles files) => (_clipboard, _isOwn) = (files, false);

    FileDropEffects IFileDragSource.Drag(IReadOnlyList<string> paths)
    {
        Dragged.Add(paths);
        return FileDropEffects.None;
    }

    async Task<FileOperationResult> IFileOperationRunner.Run(FileOperationRequest request)
    {
        Requests.Add(request);
        await OperationDelay;
        return await _runner.Run(request with { Options = request.Options | FileOperationOptions.Silent });
    }
}
