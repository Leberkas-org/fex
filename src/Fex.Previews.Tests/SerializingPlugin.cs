using System.Text.Json;

namespace Fex.Previews.Tests;

/// <summary>
/// Turns every request and result into bytes and back, as a proxy for another process would have to. Shows that the contract
/// does not depend on a shared process.
/// </summary>
public sealed class SerializingPlugin(IPreviewPlugin inner) : IPreviewPlugin
{
    private static readonly Type[] Results = typeof(PreviewResult).GetNestedTypes();

    public PreviewPluginInfo Info { get; } =
        JsonSerializer.Deserialize<PreviewPluginInfo>(JsonSerializer.SerializeToUtf8Bytes(inner.Info))!;

    public async Task<PreviewResult> CreatePreview(PreviewRequest request, CancellationToken cancellationToken)
    {
        var received = JsonSerializer.Deserialize<PreviewRequest>(JsonSerializer.SerializeToUtf8Bytes(request))!;
        var (type, bytes) = Write(await inner.CreatePreview(received, cancellationToken));
        return (PreviewResult)JsonSerializer.Deserialize(bytes, Results.Single(t => t.Name == type))!;
    }

    public static (string Type, byte[] Bytes) Write(PreviewResult result) =>
        (result.GetType().Name, JsonSerializer.SerializeToUtf8Bytes(result, result.GetType()));
}
