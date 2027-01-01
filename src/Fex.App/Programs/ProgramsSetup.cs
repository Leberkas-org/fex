using Fex.Core.Programs;
using Fex.Windows.Claude;
using Fex.Windows.Programs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Servus.Application.Startup;

namespace Fex.App.Programs;

/// <summary>VS Code, PowerShell and Claude Code.</summary>
internal sealed class ProgramsSetup : IServiceSetupContainer
{
    public void SetupServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IExternalEditor>(_ => new VsCode());
        services.AddSingleton<ITerminal>(p => new Terminal(p.GetRequiredService<SessionSettings>()));
        services.AddSingleton<ProgramSearch>();
        services.AddSingleton<ProgramsFeature>();
    }
}
