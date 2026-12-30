namespace Fex.Core.Files;

public enum FileStepKind
{
    Copy,
    Move,
    Rename,
    Delete,
    CreateFolder,
}

/// <param name="Source">The affected item; for a new folder, the folder it is created in.</param>
/// <param name="TargetFolder">For copy and move only.</param>
/// <param name="Name">New name. Optional for copy and move.</param>
public sealed record FileStep(FileStepKind Kind, string Source, string? TargetFolder = null, string? Name = null);

[Flags]
public enum FileOperationOptions
{
    None = 0,

    /// <summary>Delete without the Recycle Bin. Windows asks for confirmation.</summary>
    Permanent = 1,

    /// <summary>Give new names to items that already exist, instead of asking.</summary>
    KeepBoth = 2,

    /// <summary>Show no dialogs at all. Conflicts and errors make the step fail. For tests.</summary>
    Silent = 4,
}

public sealed record FileOperationRequest(IReadOnlyList<FileStep> Steps, FileOperationOptions Options = FileOperationOptions.None);

/// <param name="Result">Path of the resulting item. After a deletion, its path in the Recycle Bin, or null.</param>
public sealed record FileStepResult(FileStepKind Kind, string Source, string? Result, bool Succeeded);

public sealed record FileOperationResult(IReadOnlyList<FileStepResult> Steps, bool Aborted, string? Error);

public interface IFileOperationRunner
{
    /// <summary>
    /// Runs one operation with the standard Windows dialogs. Any number can run at the same time. The dialogs have no
    /// owner window, because they must survive the window that started the operation.
    /// </summary>
    Task<FileOperationResult> Run(FileOperationRequest request);
}
