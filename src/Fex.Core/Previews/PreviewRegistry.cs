using Fex.Previews;

namespace Fex.Core.Previews;

/// <summary>The available preview plugins. Thread-safe.</summary>
public sealed class PreviewRegistry : IPreviewRegistry
{
    private readonly Lock _lock = new();

    /// <summary>With the information from the registration, because asking a plugin again could fail.</summary>
    private IReadOnlyList<(IPreviewPlugin Plugin, PreviewPluginInfo Info)> _plugins = [];

    /// <summary>Raised after a plugin was removed, on the thread that removed it.</summary>
    public event Action<IPreviewPlugin>? Removed;

    public IReadOnlyList<IPreviewPlugin> Plugins => [.. Volatile.Read(ref _plugins).Select(p => p.Plugin)];

    public IDisposable Add(IPreviewPlugin plugin)
    {
        var info = plugin.Info with { Extensions = [.. plugin.Info.Extensions] };
        lock (_lock)
        {
            if (_plugins.Any(p => p.Info.Id == info.Id))
                throw new ArgumentException($"A plugin with the identifier '{info.Id}' is already registered.", nameof(plugin));
            Volatile.Write(ref _plugins, [.. _plugins, (plugin, info)]);
        }

        return new Registration(this, plugin);
    }

    public void Remove(IPreviewPlugin plugin)
    {
        lock (_lock)
        {
            if (_plugins.All(p => p.Plugin != plugin))
                return;
            Volatile.Write(ref _plugins, [.. _plugins.Where(p => p.Plugin != plugin)]);
        }

        Removed?.Invoke(plugin);
    }

    /// <summary>Plugins for a file type, in the order in which they are asked.</summary>
    public IReadOnlyList<IPreviewPlugin> For(string path)
    {
        var extension = Path.GetExtension(path);
        return
        [
            .. Volatile.Read(ref _plugins)
                .Where(p => p.Info.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
                .OrderByDescending(p => p.Info.Priority)
                .ThenBy(p => p.Info.Id, StringComparer.Ordinal)
                .Select(p => p.Plugin),
        ];
    }

    private sealed class Registration(PreviewRegistry registry, IPreviewPlugin plugin) : IDisposable
    {
        public void Dispose() => registry.Remove(plugin);
    }
}
