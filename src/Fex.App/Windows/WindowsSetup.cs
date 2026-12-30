using Fex.App.Startup;
using Fex.Core.Sessions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Servus.Application.Startup;

namespace Fex.App.Windows;

/// <summary>The windows and what is remembered of them.</summary>
internal sealed class WindowsSetup : IServiceSetupContainer
{
    public void SetupServices(IServiceCollection services, IConfiguration configuration)
    {
        // The windows need the session, and the session asks for the windows, but only when it is saved.
        services.AddSingleton(p => new SessionStore(
            p.GetRequiredService<DataFolder>().Path, () => p.GetRequiredService<WindowManager>().Capture(), p.GetRequiredService<Action<Action>>()));
        services.AddTransient<ExplorerWindow>();
        services.AddSingleton<Func<ExplorerWindow>>(p => p.GetRequiredService<ExplorerWindow>);
        services.AddSingleton<WindowManager>();
    }
}
