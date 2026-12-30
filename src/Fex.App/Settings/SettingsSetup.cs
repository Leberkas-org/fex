using Fex.App.Startup;
using Fex.Core.JumpList;
using Fex.Core.Settings;
using Fex.Windows.Navigation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Servus.Application.Startup;

namespace Fex.App.Settings;

/// <summary>What the user has chosen.</summary>
internal sealed class SettingsSetup : IServiceSetupContainer
{
    public void SetupServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(p => new SettingsStore(p.GetRequiredService<DataFolder>().Path, KnownFolders.ForQuickAccess));
        services.AddSingleton(p => new SettingsFeature(
            p.GetRequiredService<SettingsStore>(), p.GetService<IJumpList>() is not null));
    }
}
