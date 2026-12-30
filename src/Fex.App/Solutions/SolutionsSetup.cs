using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Servus.Application.Startup;

namespace Fex.App.Solutions;

/// <summary>Solutions of .NET with their projects.</summary>
internal sealed class SolutionsSetup : IServiceSetupContainer
{
    public void SetupServices(IServiceCollection services, IConfiguration configuration) => services.AddSingleton<SolutionFeature>();
}
