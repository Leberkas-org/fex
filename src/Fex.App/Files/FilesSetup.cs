using Akka.Actor;
using Fex.App.Updates;
using Fex.Core.ContextMenu;
using Fex.Core.Files;
using Fex.Core.Programs;
using Fex.Windows.ContextMenu;
using Fex.Windows.Files;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Servus.Akka;
using Servus.Application.Startup;

namespace Fex.App.Files;

/// <summary>Reading, showing and changing files, with the menu of Windows.</summary>
internal sealed class FilesSetup : IServiceSetupContainer
{
    public void SetupServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<ShellMenu>();
        services.AddSingleton<IShellMenu>(p => p.GetRequiredService<ShellMenu>());
        services.AddSingleton<IShellLauncher>(p => p.GetRequiredService<ShellMenu>());
        services.AddSingleton<FileTransfer>();
        services.AddSingleton<IFileClipboard>(p => p.GetRequiredService<FileTransfer>());
        services.AddSingleton<IFileDragSource>(p => p.GetRequiredService<FileTransfer>());
        services.AddSingleton<IFileOperationRunner, FileOperationRunner>();
        services.AddSingleton<IShellImages, ShellImages>();
        services.AddSingleton<IFileTypeNames, ShellTypeNames>();
        services.AddSingleton<IComparer<string>, ExplorerNameComparer>();

        services.AddSingleton<ItemArranger>();
        services.AddSingleton(_ => new DeviceThreads());
        services.AddSingleton<IFileOperations>(p => new TrackedFileOperations(
            new FileOperations(p.GetRequiredService<ActorSystem>().GetActor<OperationsActor>()), p.GetRequiredService<RunningWork>()));
        services.AddSingleton(p => new ImageCache(p.GetRequiredService<IShellImages>(), p.GetRequiredService<Action<Action>>()));
        services.AddSingleton<FilesFeature>();
    }
}
