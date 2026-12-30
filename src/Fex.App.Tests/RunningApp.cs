using Fex.App.Git;
using Fex.App.Navigation;
using Fex.App.Programs;
using Fex.App.Startup;
using Fex.App.Tabs;
using Fex.App.Updates;
using Fex.App.Windows;
using Fex.Core.Files;
using Fex.Core.Navigation;
using Fex.Core.Previews;
using Fex.Core.Sessions;
using Fex.Core.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace Fex.App.Tests;

/// <summary>One start of the app, with the parts that tests look at.</summary>
public sealed class RunningApp : IDisposable
{
    private readonly AppHost _host;

    public RunningApp(AppHost host)
    {
        _host = host;
        Provider = host.WaitForStart();

        // The tests may ask for it before the first folder is read.
        Provider.GetRequiredService<IFolderReader>();
    }

    public IServiceProvider Provider { get; }

    public SettingsStore Settings => Get<SettingsStore>();

    public SessionStore Session => Get<SessionStore>();

    public WindowManager Windows => Get<WindowManager>();

    public AppUpdates Updates => Get<AppUpdates>();

    public RunningWork Work => Get<RunningWork>();

    public ProgramSearch Programs => Get<ProgramSearch>();

    public PreviewRegistry PreviewPlugins => Get<PreviewRegistry>();

    public IFileOperations Operations => Get<IFileOperations>();

    public Clones Clones => Get<Clones>();

    public Portraits Portraits => Get<Portraits>();

    public TabViewModel OpenTab(Location location) => Get<TabOpener>().Open(location);

    public Task<IReadOnlyList<FolderItem>> ReadSubfolders(Location location) => Get<SubfolderReader>().Read(location);

    public void Dispose() => _host.Stop();

    private T Get<T>()
        where T : notnull => Provider.GetRequiredService<T>();
}
