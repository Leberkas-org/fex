using Fex.Core.ContextMenu;
using Fex.Core.Files;

namespace Fex.App.Files;

/// <summary>What windows need to show and change files.</summary>
public sealed record FilesFeature(
    ImageCache Images,
    IFileTypeNames TypeNames,
    IFileOperations Operations,
    IFileClipboard Clipboard,
    IFileDragSource DragSource,
    IShellMenu Menu);
