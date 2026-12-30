using Fex.Core.Files;
using Fex.Core.Navigation;
using Fex.Core.Settings;
using Fex.Windows.Navigation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Servus.Application.Startup;

namespace Fex.App.Navigation;

/// <summary>Drives, pinned folders and what they contain.</summary>
internal sealed class NavigationSetup : IServiceSetupContainer
{
    public void SetupServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(_ => KnownFolders.Defaults());
        services.AddSingleton<IDriveSource, SystemDrives>();
        services.AddSingleton<IPinnedFolders>(p => p.GetRequiredService<SettingsStore>());
        services.AddSingleton(p => new LocationReader(
            new DiskFolderReader(), p.GetRequiredService<IDriveSource>(), p.GetRequiredService<IPinnedFolders>(), p.GetRequiredService<DefaultPins>()));
        services.AddSingleton<IFolderReader>(p => p.GetRequiredService<LocationReader>());
        services.AddSingleton<SubfolderReader>();
        services.AddSingleton<NavigationFeature>();
    }
}
