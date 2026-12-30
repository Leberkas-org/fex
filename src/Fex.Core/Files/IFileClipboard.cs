namespace Fex.Core.Files;

public sealed record ClipboardFiles(IReadOnlyList<string> Paths, bool IsCut);

/// <summary>Files on the Windows clipboard. All members belong to the UI thread.</summary>
public interface IFileClipboard
{
    void Set(IReadOnlyList<string> paths, bool cut);

    ClipboardFiles? Get();

    /// <summary>True while the clipboard still holds what <see cref="Set"/> put there.</summary>
    bool IsOwn { get; }

    void Clear();
}
