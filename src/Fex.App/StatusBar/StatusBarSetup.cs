using Fex.Core.StatusBar;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Servus.Application.Startup;

namespace Fex.App.StatusBar;

/// <summary>What the status bar shows beside files and repositories.</summary>
internal sealed class StatusBarSetup : IServiceSetupContainer
{
    public void SetupServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<ReadDriveSpace>(_ => ReadSpace);
        services.AddSingleton<StatusBarFeature>();
    }

    private static DriveSpace? ReadSpace(string root)
    {
        try
        {
            var drive = new DriveInfo(root);
            return drive.IsReady ? new DriveSpace(drive.AvailableFreeSpace, drive.TotalSize) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
