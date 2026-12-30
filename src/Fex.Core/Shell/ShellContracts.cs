using Fex.Core.Folders;
using Fex.Core.Locations;

namespace Fex.Core.Shell;

/// <summary>Pixels as 32-bit BGRA with premultiplied alpha, top row first, without padding.</summary>
public sealed record PixelImage(int Width, int Height, byte[] Pixels);

public interface IShellImages
{
    /// <summary>The icon Windows shows for a file, folder or drive. Blocks; needs a single-threaded apartment.</summary>
    PixelImage? LoadIcon(string path, int size);

    /// <summary>A picture of the content, or null if Windows has none.</summary>
    PixelImage? LoadThumbnail(string path, int size);
}

public interface IShellLauncher
{
    /// <summary>Opens a file with its default program, or lets the user choose one if there is none.</summary>
    /// <returns>An error message, or null.</returns>
    Task<string?> Open(string path);

    /// <summary>Shows a page in the default browser.</summary>
    /// <param name="address">With http or https. Everything else is refused, because it could start a program.</param>
    /// <returns>An error message, or null.</returns>
    Task<string?> OpenWebsite(Uri address);

    /// <exception cref="TimeoutException">An installed program does not respond.</exception>
    Task ShowProperties(IReadOnlyList<string> paths, nint window);
}

/// <summary>The program for working on a whole folder: VS Code.</summary>
public interface IExternalEditor
{
    /// <summary>Path of the installed program, or null. Reads the registry and the disk.</summary>
    string? Find();

    /// <summary>Opens a folder in the program that <see cref="Find"/> returned. It keeps running when this app ends.</summary>
    /// <returns>An error message, or null.</returns>
    Task<string?> Open(string program, string folder);
}

/// <summary>Which program Windows+E opens.</summary>
public enum ExplorerKeyOwner
{
    /// <summary>Windows Explorer, unless something unknown has changed it.</summary>
    Windows,
    App,
    Other,
}

/// <param name="Program">File name of another program that has the shortcut.</param>
public sealed record ExplorerKeyState(ExplorerKeyOwner Owner, string? Program = null);

/// <summary>Lets Windows+E open this app, for the current user. Both methods use the registry.</summary>
public interface IExplorerKey
{
    ExplorerKeyState Read();

    /// <summary>Takes the shortcut, or returns it to Windows if this app has it.</summary>
    /// <returns>An error message, or null.</returns>
    string? Set(bool isOn);
}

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

/// <summary>Commands from the Windows menu that the app carries out itself.</summary>
public enum ShellMenuCommand
{
    /// <summary>The menu was closed, or Windows runs the command.</summary>
    None,
    Open,
    Rename,
    Cut,
    Copy,
    Paste,
    Delete,

    /// <summary>An item was created from the New submenu.</summary>
    New,

    /// <summary>The app's own entry for Quick access was chosen.</summary>
    Pin,
}

/// <summary>The app's own entry for Quick access, which replaces the one that changes Windows Explorer's pins.</summary>
public enum PinEntry
{
    None,
    Pin,
    Unpin,
}

/// <param name="At">In physical pixels of the screen. At the pointer if null.</param>
/// <param name="StillWanted">Asked before the menu appears, because the user may do something else while it is built.</param>
public sealed record MenuRequest(nint Window, bool Extended, PinEntry Pin, (int X, int Y)? At, Func<bool> StillWanted);

/// <summary>
/// The classic menu. The app stays usable while Windows builds it. If an installed program does not respond in time, a
/// menu with the app's own commands appears instead.
/// </summary>
public interface IShellMenu
{
    /// <summary>Completes when the menu is closed. Commands of Windows may still be running then.</summary>
    /// <exception cref="TimeoutException">An installed program stopped responding after the menu was shown.</exception>
    Task<ShellMenuCommand> ShowForItems(IReadOnlyList<string> paths, MenuRequest request);

    Task<ShellMenuCommand> ShowForBackground(FolderLocation folder, MenuRequest request);

    /// <summary>Makes the first menu appear faster.</summary>
    Task Prepare();
}
