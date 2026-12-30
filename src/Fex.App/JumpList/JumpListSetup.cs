using Fex.Core.JumpList;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Servus.Application.Startup;

namespace Fex.App.JumpList;

/// <summary>The pinned folders in the menu of the taskbar icon.</summary>
/// <param name="jumpList">Null if this copy must not change it.</param>
internal sealed class JumpListSetup(IJumpList? jumpList) : IServiceSetupContainer
{
    public void SetupServices(IServiceCollection services, IConfiguration configuration)
    {
        if (jumpList is null)
            return;
        services.AddSingleton(jumpList);
        services.AddSingleton<JumpListUpdates>();
    }
}
