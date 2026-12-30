using Fex.Core.Files;
using Fex.Core.Settings;
using Fex.Core.Tabs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Servus.Application.Startup;

namespace Fex.App.Tabs;

/// <summary>The folders that tabs show and follow.</summary>
internal sealed class TabsSetup : IServiceSetupContainer
{
    public void SetupServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<Func<Location, FolderSort>>(p =>
        {
            var settings = p.GetRequiredService<SettingsStore>();
            return location => settings.ViewOf(location).Sort;
        });
        services.AddSingleton<TabServices>();
        services.AddSingleton<ITabService, TabService>();
        services.AddSingleton<TabOpener>();
    }
}
