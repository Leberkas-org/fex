using Fex.App.Startup;
using Fex.Core.Claude;
using Fex.Windows.Claude;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Servus.Application.Startup;

namespace Fex.App.Claude;

/// <summary>The sessions of Claude Code on this computer.</summary>
internal sealed class ClaudeSetup : IServiceSetupContainer
{
    public void SetupServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IClaudeCode>(_ => new ClaudeCode());
        services.AddSingleton(p =>
        {
            var folder = p.GetRequiredService<DataFolder>().Path;
            return new SessionSettings(Path.GetDirectoryName(folder)!, Path.GetFileName(folder));
        });
        services.AddSingleton(p => new ClaudeSessions(p.GetRequiredService<IClaudeCode>(), p.GetRequiredService<TimeProvider>(), p.GetRequiredService<Action<Action>>()));
        services.AddSingleton<ClaudeFeature>();
        services.AddSingleton<ClaudeTracker>();
    }
}
