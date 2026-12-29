using Akka.Actor;
using Fex.Previews;

namespace Fex.Core.Previews;

/// <summary>Finds a plugin for the latest request and makes sure that no plugin can hold up the others.</summary>
internal sealed class PreviewActor : ReceiveActor, IWithTimers
{
    private readonly PreviewRegistry _registry;
    private readonly PreviewLimits _limits;
    private readonly Action<PreviewUpdate> _publish;
    private readonly IActorRef _self;

    /// <summary>All unfinished calls, including cancelled ones whose plugin has not returned yet.</summary>
    private readonly HashSet<Call> _calls = [];
    private readonly LinkedList<IPreviewPlugin> _candidates = [];
    private PreviewRequest? _request;
    private Call? _current;

    /// <summary>The first candidate has too many unfinished calls.</summary>
    private bool _isWaiting;

    public PreviewActor(PreviewRegistry registry, PreviewLimits limits, Action<PreviewUpdate> publish)
    {
        _registry = registry;
        _limits = limits;
        _publish = publish;
        _self = Self;
        Receive<Show>(m => OnShow(m.Request));
        Receive<Start>(_ => OnStart());
        Receive<Ended>(m => OnEnded(m.Call, m.Result));
        Receive<Deadline>(m => OnDeadline(m.Call));
        Receive<PluginRemoved>(m => OnPluginRemoved(m.Plugin));
    }

    public ITimerScheduler Timers { get; set; } = null!;

    protected override void PreStart() => _registry.Removed += OnRemoved;

    protected override void PostStop()
    {
        _registry.Removed -= OnRemoved;
        foreach (var call in _calls)
            call.Cancellation.Cancel();
    }

    private void OnRemoved(IPreviewPlugin plugin) => _self.Tell(new PluginRemoved(plugin));

    private void OnShow(PreviewRequest? request)
    {
        _current?.Cancellation.Cancel();
        _current = null;
        _isWaiting = false;
        _candidates.Clear();
        _request = request;
        if (request is null)
            Timers.Cancel(nameof(Start));
        else
            Timers.StartSingleTimer(nameof(Start), new Start(), _limits.Delay);
    }

    private void OnStart()
    {
        if (_request is null)
            return;
        foreach (var plugin in _registry.For(_request.Path))
            _candidates.AddLast(plugin);
        AskNext(_request);
    }

    private void AskNext(PreviewRequest request)
    {
        _isWaiting = false;
        while (_candidates.First is { Value: var plugin })
        {
            // It may have been removed since the candidates were collected.
            if (!_registry.Plugins.Contains(plugin))
            {
                _candidates.RemoveFirst();
                continue;
            }

            if (_calls.Count(c => c.Plugin == plugin) >= _limits.MaxCalls)
            {
                _isWaiting = true;
                return;
            }

            _candidates.RemoveFirst();
            Begin(plugin, request);
            return;
        }

        _publish(new PreviewUpdate(request, PreviewStatus.Unsupported));
    }

    private void Begin(IPreviewPlugin plugin, PreviewRequest request)
    {
        var call = new Call(plugin, new CancellationTokenSource());
        _current = call;
        _calls.Add(call);
        Timers.StartSingleTimer(call, new Deadline(call), _limits.Timeout);

        var token = call.Cancellation.Token;
        Task.Run(async () =>
        {
            PreviewResult result;
            try
            {
                result = await plugin.CreatePreview(request, token);
            }
            catch (Exception)
            {
                // Plugins may be written by anyone, and any of their exceptions means the same to the user.
                result = new PreviewResult.Failed("This file can't be previewed.");
            }

            _self.Tell(new Ended(call, result));
        });
    }

    private void OnEnded(Call call, PreviewResult result)
    {
        _calls.Remove(call);
        Timers.Cancel(call);
        call.Cancellation.Dispose();
        if (_request is null)
            return;

        if (call == _current)
        {
            _current = null;
            if (result is PreviewResult.NotSupported)
                AskNext(_request);
            else
                _publish(new PreviewUpdate(_request, PreviewStatus.Ready, result));
        }
        else if (_isWaiting)
        {
            AskNext(_request);
        }
    }

    private void OnDeadline(Call call)
    {
        if (!_calls.Contains(call))
            return;
        call.IsLate = true;
        call.Cancellation.Cancel();
        if (call == _current)
        {
            _current = null;
            _publish(new PreviewUpdate(_request!, PreviewStatus.TimedOut));
        }

        // Nothing can stop a call that ignores its cancellation. Before they use up all threads, no new ones are made.
        if (_calls.Count(c => c.Plugin == call.Plugin && c.IsLate) >= _limits.MaxCalls)
            _registry.Remove(call.Plugin);
    }

    private void OnPluginRemoved(IPreviewPlugin plugin)
    {
        foreach (var call in _calls.Where(c => c.Plugin == plugin))
            call.Cancellation.Cancel();
        if (_request is null || !(_isWaiting || _current?.Plugin == plugin))
            return;
        _current = null;
        AskNext(_request);
    }

    internal sealed record Show(PreviewRequest? Request);

    private sealed record Start;

    private sealed record Ended(Call Call, PreviewResult Result);

    private sealed record Deadline(Call Call);

    private sealed record PluginRemoved(IPreviewPlugin Plugin);

    private sealed class Call(IPreviewPlugin plugin, CancellationTokenSource cancellation)
    {
        public IPreviewPlugin Plugin => plugin;

        public CancellationTokenSource Cancellation => cancellation;

        public bool IsLate { get; set; }
    }
}
