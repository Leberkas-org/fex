namespace Fex.Core.Files;

[Flags]
public enum FileDropEffects
{
    None = 0,
    Copy = 1,
    Move = 2,
    Link = 4,
}

public interface IFileDragSource
{
    /// <summary>Drags files until the mouse button is released. Must be called on the UI thread.</summary>
    FileDropEffects Drag(IReadOnlyList<string> paths);
}
