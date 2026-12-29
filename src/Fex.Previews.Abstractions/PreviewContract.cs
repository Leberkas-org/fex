namespace Fex.Previews;

// Everything a plugin receives and returns is plain, immutable data. A plugin can therefore also be a proxy that forwards
// requests to another process.

/// <param name="Id">Unique and stable, for example "fex.text".</param>
/// <param name="Name">For people.</param>
/// <param name="Extensions">Supported types with the dot, such as ".txt". An empty text stands for files without one.</param>
/// <param name="Priority">If several plugins support a type, the one with the highest priority is asked first.</param>
public sealed record PreviewPluginInfo(string Id, string Name, IReadOnlyList<string> Extensions, int Priority = 0);

/// <param name="Width">Space for the preview in physical pixels.</param>
/// <param name="Height">Space for the preview in physical pixels.</param>
/// <param name="Scaling">Physical pixels per logical pixel.</param>
public sealed record PreviewRequest(string Path, int Width, int Height, double Scaling, bool IsDark);

public abstract record PreviewResult
{
    /// <param name="IsShortened">The file contains more than is shown.</param>
    public sealed record Text(string Content, bool IsShortened = false) : PreviewResult;

    /// <param name="Stride">Bytes per row.</param>
    /// <param name="OriginalWidth">Size of the image itself, which may be larger than the returned pixels.</param>
    /// <param name="OriginalHeight">Size of the image itself, which may be larger than the returned pixels.</param>
    public sealed record Image(
        int Width, int Height, int Stride, PreviewPixelFormat Format, byte[] Pixels, int OriginalWidth, int OriginalHeight)
        : PreviewResult;

    /// <param name="Rows">Each with one cell per column.</param>
    public sealed record Table(
        IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows, bool IsShortened = false) : PreviewResult;

    public sealed record Properties(IReadOnlyList<PreviewProperty> Items) : PreviewResult;

    /// <summary>The plugin does not handle this particular file. The next plugin is asked.</summary>
    public sealed record NotSupported : PreviewResult;

    /// <param name="Message">Shown to the user.</param>
    public sealed record Failed(string Message) : PreviewResult;
}

public sealed record PreviewProperty(string Name, string Value);

public enum PreviewPixelFormat
{
    /// <summary>32 bits per pixel: blue, green, red, alpha. Colors are premultiplied with alpha.</summary>
    Bgra32Premultiplied,
}

public interface IPreviewPlugin
{
    /// <summary>Must not change while the plugin is registered.</summary>
    PreviewPluginInfo Info { get; }

    /// <summary>
    /// Called on a background thread, possibly several times at once. Must neither change the file nor keep others from
    /// changing or deleting it, and should end soon after a cancellation.
    /// </summary>
    Task<PreviewResult> CreatePreview(PreviewRequest request, CancellationToken cancellationToken);
}

public interface IPreviewRegistry
{
    /// <summary>Can be called at any time and from any thread. Disposing the result removes the plugin again.</summary>
    /// <exception cref="ArgumentException">A plugin with the same identifier is registered.</exception>
    IDisposable Add(IPreviewPlugin plugin);
}
