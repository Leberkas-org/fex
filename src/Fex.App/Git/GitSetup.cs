using Akka.Actor;
using Fex.App.Startup;
using Fex.Core.Files;
using Fex.Core.Git;
using Fex.Core.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Servus.Akka;
using Servus.Application.Startup;

namespace Fex.App.Git;

/// <summary>Repositories, clones and the pictures of authors.</summary>
internal sealed class GitSetup : IServiceSetupContainer
{
    public void SetupServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(p => new GitRunner(Path.Combine(p.GetRequiredService<DataFolder>().Path, "git")));
        services.AddSingleton(p => new RepositoryServices(
            p.GetRequiredService<GitRunner>(), p.GetRequiredService<SettingsStore>().AreHooksApproved));
        services.AddSingleton(p =>
        {
            var system = p.GetRequiredService<ActorSystem>();
            return new RepositoryService(
                system, p.GetRequiredService<DeviceThreads>(), p.GetRequiredService<GitRunner>(), system.GetActor<RepositoriesActor>());
        });
        services.AddSingleton<Clones>();
        services.AddSingleton<Func<IAvatars>>(p =>
        {
            var folder = Path.Combine(p.GetRequiredService<DataFolder>().Path, "avatars");
            return () => new Avatars(folder, Avatars.Web(), TimeProvider.System);
        });
        services.AddSingleton<Portraits>();
        services.AddSingleton<GitFeature>();
    }
}
