using Akka.Actor;
using Fex.Previews;

namespace Fex.Core.Previews;

public enum PreviewStatus
{
    Ready,

    /// <summary>No plugin supports the file.</summary>
    Unsupported,
    TimedOut,
}

/// <param name="Request">The request this is the answer to, the same instance.</param>
public sealed record PreviewUpdate(PreviewRequest Request, PreviewStatus Status, PreviewResult? Result = null);

/// <param name="Delay">Wait before a preview starts, so that moving quickly through files starts none.</param>
/// <param name="Timeout">For one call of a plugin.</param>
/// <param name="MaxCalls">
/// Unfinished calls per plugin. If that many ignore their cancellation, the plugin is removed until the next start.
/// </param>
public sealed record PreviewLimits(TimeSpan Delay, TimeSpan Timeout, int MaxCalls)
{
    public static PreviewLimits Default { get; } = new(TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(10), 4);
}

/// <summary>Creates previews for one pane. Disposing it cancels all of its work.</summary>
public interface IPreviewSession : IDisposable
{
    /// <summary>Replaces the current request. Null only cancels it.</summary>
    void Show(PreviewRequest? request);
}

public sealed class PreviewService(ActorSystem system, PreviewRegistry registry, PreviewLimits limits)
{
    /// <param name="publish">Called on an actor thread. Answers can cross with a new request, so compare them.</param>
    public IPreviewSession Open(Action<PreviewUpdate> publish) =>
        new Session(system, system.ActorOf(Props.Create(() => new PreviewActor(registry, limits, publish))));

    private sealed class Session(ActorSystem system, IActorRef actor) : IPreviewSession
    {
        public void Show(PreviewRequest? request) => actor.Tell(new PreviewActor.Show(request));

        public void Dispose() => system.Stop(actor);
    }
}
