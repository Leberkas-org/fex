using Akka.Actor;
using Fex.Core.Previews;
using Fex.Previews.BuiltIn;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Servus.Application.Startup;

namespace Fex.App.Previews;

/// <summary>The previews and the plugins that make them.</summary>
internal sealed class PreviewsSetup : IServiceSetupContainer
{
    public void SetupServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(_ =>
        {
            var plugins = new PreviewRegistry();
            plugins.Add(new TextPreviewPlugin());
            plugins.Add(new ImagePreviewPlugin());
            plugins.Add(new SvgPreviewPlugin());
            plugins.Add(new MarkdownPreviewPlugin());
            return plugins;
        });
        services.AddSingleton(p => new PreviewService(
            p.GetRequiredService<ActorSystem>(), p.GetRequiredService<PreviewRegistry>(), PreviewLimits.Default));
    }
}
