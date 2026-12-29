using System.Text.Json.Serialization;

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
    /// <param name="Spans">Parts of source code, sorted and without overlaps. Everything else has the normal text color.</param>
    public sealed record Text(string Content, bool IsShortened = false, IReadOnlyList<CodeSpan>? Spans = null) : PreviewResult;

    /// <param name="Stride">Bytes per row.</param>
    /// <param name="OriginalWidth">Size of the image itself, which may be larger than the returned pixels.</param>
    /// <param name="OriginalHeight">Size of the image itself, which may be larger than the returned pixels.</param>
    /// <param name="IsScalable">
    /// It is sharp at every size. It fills the available space and is requested again when there is more, or when the theme changes.
    /// </param>
    public sealed record Image(
        int Width, int Height, int Stride, PreviewPixelFormat Format, byte[] Pixels, int OriginalWidth, int OriginalHeight,
        bool IsScalable = false)
        : PreviewResult;

    /// <param name="Rows">Each with one cell per column.</param>
    public sealed record Table(
        IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows, bool IsShortened = false) : PreviewResult;

    public sealed record Properties(IReadOnlyList<PreviewProperty> Items) : PreviewResult;

    /// <summary>A formatted page.</summary>
    /// <param name="IsShortened">The file contains more than is shown.</param>
    public sealed record Document(IReadOnlyList<DocumentBlock> Blocks, bool IsShortened = false) : PreviewResult;

    /// <summary>The plugin does not handle this particular file. The next plugin is asked.</summary>
    public sealed record NotSupported : PreviewResult;

    /// <param name="Message">Shown to the user.</param>
    public sealed record Failed(string Message) : PreviewResult;
}

/// <summary>A part of a text. The app chooses the colors, so that they fit its theme.</summary>
public readonly record struct CodeSpan(int Start, int Length, CodeStyle Style);

public enum CodeStyle
{
    Keyword,
    String,
    Number,
    Comment,
    Type,
    Function,

    /// <summary>Tags of HTML and XML, and headings of settings.</summary>
    Tag,

    /// <summary>Attributes of HTML and XML, and names of settings.</summary>
    Attribute,
}

/// <summary>A part of a document below the previous one.</summary>
[JsonDerivedType(typeof(Heading), "heading")]
[JsonDerivedType(typeof(Paragraph), "paragraph")]
[JsonDerivedType(typeof(BulletList), "list")]
[JsonDerivedType(typeof(Quote), "quote")]
[JsonDerivedType(typeof(Code), "code")]
[JsonDerivedType(typeof(Grid), "table")]
[JsonDerivedType(typeof(Picture), "picture")]
[JsonDerivedType(typeof(Line), "line")]
public abstract record DocumentBlock
{
    private DocumentBlock()
    {
    }

    /// <param name="Level">From 1 for the largest to 6.</param>
    /// <param name="Name">Links to "#name" lead here.</param>
    public sealed record Heading(int Level, IReadOnlyList<DocumentRun> Text, string? Name = null) : DocumentBlock;

    public sealed record Paragraph(IReadOnlyList<DocumentRun> Text) : DocumentBlock;

    /// <param name="FirstNumber">Null if the items have no numbers.</param>
    public sealed record BulletList(IReadOnlyList<DocumentItem> Items, int? FirstNumber = null) : DocumentBlock;

    public sealed record Quote(IReadOnlyList<DocumentBlock> Blocks) : DocumentBlock;

    /// <param name="Spans">As for <see cref="PreviewResult.Text"/>.</param>
    public sealed record Code(string Text, IReadOnlyList<CodeSpan>? Spans = null) : DocumentBlock;

    /// <param name="Rows">Each with one cell per column.</param>
    public sealed record Grid(IReadOnlyList<DocumentColumn> Columns, IReadOnlyList<IReadOnlyList<DocumentCell>> Rows) : DocumentBlock;

    /// <param name="Description">For screen readers, and if the picture cannot be shown.</param>
    /// <param name="Width">In logical pixels. Null for the size of the image itself.</param>
    /// <param name="Link">See <see cref="DocumentRun"/>.</param>
    public sealed record Picture(PreviewResult.Image Image, string Description, double? Width = null, string? Link = null) : DocumentBlock;

    public sealed record Line : DocumentBlock;
}

/// <param name="IsDone">Null if it is not a task.</param>
public sealed record DocumentItem(IReadOnlyList<DocumentBlock> Blocks, bool? IsDone = null);

public sealed record DocumentCell(IReadOnlyList<DocumentBlock> Blocks);

public sealed record DocumentColumn(DocumentCell Header, DocumentAlignment Alignment = DocumentAlignment.Left);

public enum DocumentAlignment
{
    Left,
    Center,
    Right,
}

/// <param name="Text">Can contain line breaks.</param>
/// <param name="Link">
/// The address as it is in the file: a web address, a path relative to the file, or "#" and the name of a heading. The app
/// decides what it opens.
/// </param>
public sealed record DocumentRun(string Text, RunStyle Style = RunStyle.None, string? Link = null);

[Flags]
public enum RunStyle
{
    None = 0,
    Bold = 1,
    Italic = 2,
    Strikethrough = 4,
    Code = 8,

    /// <summary>The description of a picture that is not shown.</summary>
    MissingPicture = 16,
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
