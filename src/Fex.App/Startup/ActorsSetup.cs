using System.Diagnostics.CodeAnalysis;
using Akka.Hosting;
using Fex.Core.Files;
using Fex.Core.Git;
using Microsoft.Extensions.DependencyInjection;
using Servus.Akka;
using Servus.Akka.Startup;

namespace Fex.App.Startup;

/// <summary>The actor system, and the actors that live as long as the app.</summary>
internal sealed class ActorsSetup : ActorSystemSetupContainer
{
    protected override string GetActorSystemName() => "fex";

    // Servus.Akka does not tell the compiler yet that it needs the constructors, and it would remove them.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(OperationsActor))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(RepositoriesActor))]
    protected override void BuildSystem(AkkaConfigurationBuilder builder, IServiceProvider serviceProvider) => builder
        .AddHocon("akka.stdout-loglevel = WARNING\nakka.loglevel = WARNING", HoconAddMode.Prepend)
        .WithResolvableActors(actors => actors
            .Register<OperationsActor>("operations", serviceProvider.GetRequiredService<IFileOperationRunner>(), FileOperationOptions.None)
            .Register<RepositoriesActor>("repositories"));
}
