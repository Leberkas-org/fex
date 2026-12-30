using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Servus.Application.Startup;

namespace Fex.App.Updates;

/// <summary>Updates, and the work they must not interrupt.</summary>
/// <param name="updater">Null if this copy is not to be updated.</param>
internal sealed class UpdatesSetup(IUpdater? updater) : IServiceSetupContainer
{
    public void SetupServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<RunningWork>();
        if (updater is not null)
            services.AddSingleton(updater);
        services.AddSingleton(p => new AppUpdates(
            p.GetService<IUpdater>(), p.GetRequiredService<RunningWork>(), p.GetRequiredService<TimeProvider>(), p.GetRequiredService<Action<Action>>()));
    }
}
