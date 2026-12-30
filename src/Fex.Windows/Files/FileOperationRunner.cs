using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Fex.Core.Files;
using Fex.Windows.ContextMenu;
using Fex.Windows.Interop;

namespace Fex.Windows.Files;

/// <summary>Carries out file operations with the Windows engine, including its progress, conflict and permission dialogs.</summary>
public sealed partial class FileOperationRunner : IFileOperationRunner
{
    [Flags]
    private enum Flags : uint
    {
        Silent = 0x4,
        RenameOnCollision = 0x8,
        NoConfirmation = 0x10,
        AllowUndo = 0x40,
        NoConfirmMakeDirectory = 0x200,
        NoErrorUi = 0x400,
        WantNukeWarning = 0x4000,
        ShowElevationPrompt = 0x40000,
        RecycleOnDelete = 0x80000,
        PreserveFileExtensions = 0x200000,
    }

    private static readonly Guid OperationClass = new("3ad05575-8857-4850-9277-11b85bdb8e09");
    private static readonly Guid OperationId = new("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8");

    public Task<FileOperationResult> Run(FileOperationRequest request) =>
        ShellThread.Run("fex file operation", () => Perform(request));

    private static FileOperationResult Perform(FileOperationRequest request)
    {
        var sink = new Sink([.. request.Steps.Select(s => s.Source)]);
        try
        {
            Native.Check(Native.CoCreateInstance(OperationClass, 0, 0x17, OperationId, out var pointer));
            var operation = Native.Wrap<IFileOperation>(pointer);
            operation.SetOperationFlags((uint)FlagsFor(request));
            var cookie = operation.Advise(sink);

            foreach (var step in request.Steps)
                Queue(operation, step);

            var result = operation.PerformOperations();
            var aborted = operation.GetAnyOperationsAborted() != 0;
            operation.Unadvise(cookie);

            // Windows has already explained a cancelled or failed operation, unless it was silent.
            return new FileOperationResult(sink.Results, aborted || result < 0, null);
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new FileOperationResult(sink.Results, true, e.Message);
        }
    }

    private static Flags FlagsFor(FileOperationRequest request)
    {
        var flags = Flags.NoConfirmMakeDirectory | Flags.ShowElevationPrompt;
        var deletes = request.Steps.Any(s => s.Kind == FileStepKind.Delete);
        if (!request.Options.HasFlag(FileOperationOptions.Permanent))
        {
            flags |= Flags.AllowUndo;

            // Windows asks before deleting where there is no Recycle Bin, and otherwise only if the user has turned that
            // on. With NoConfirmation it would silently delete for good on network shares, in spite of WantNukeWarning.
            if (deletes)
                flags |= Flags.RecycleOnDelete | Flags.WantNukeWarning;
        }

        if (request.Options.HasFlag(FileOperationOptions.KeepBoth))
            flags |= Flags.RenameOnCollision | Flags.PreserveFileExtensions;
        if (request.Options.HasFlag(FileOperationOptions.Silent))
            flags |= Flags.Silent | Flags.NoConfirmation | Flags.NoErrorUi;
        return flags;
    }

    private static void Queue(IFileOperation operation, FileStep step)
    {
        var source = Native.Item(step.Source);
        switch (step.Kind)
        {
            case FileStepKind.Copy:
                operation.CopyItem(source, Native.Item(step.TargetFolder!), step.Name, null);
                break;
            case FileStepKind.Move:
                operation.MoveItem(source, Native.Item(step.TargetFolder!), step.Name, null);
                break;
            case FileStepKind.Rename:
                operation.RenameItem(source, step.Name!, null);
                break;
            case FileStepKind.Delete:
                operation.DeleteItem(source, null);
                break;
            case FileStepKind.CreateFolder:
                operation.NewItem(source, (uint)FileAttributes.Directory, step.Name!, null, null);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(step));
        }
    }

    /// <summary>
    /// Records what really happened. Contents of folders are reported too when Windows handles them one by one, so
    /// only the requested items are kept.
    /// </summary>
    [GeneratedComClass]
    private sealed partial class Sink(IEnumerable<string> sources) : IFileOperationProgressSink
    {
        private readonly HashSet<string> _sources = new(sources, StringComparer.OrdinalIgnoreCase);

        public List<FileStepResult> Results { get; } = [];

        public void PostRenameItem(uint flags, IShellItem item, string? newName, int result, IShellItem? created) =>
            Add(FileStepKind.Rename, item, result, created);

        public void PostMoveItem(uint flags, IShellItem item, IShellItem folder, string? newName, int result, IShellItem? created) =>
            Add(FileStepKind.Move, item, result, created);

        public void PostCopyItem(uint flags, IShellItem item, IShellItem folder, string? newName, int result, IShellItem? created) =>
            Add(FileStepKind.Copy, item, result, created);

        public void PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? created) =>
            Add(FileStepKind.Delete, item, result, created);

        public void PostNewItem(uint flags, IShellItem folder, string? newName, string? template, uint attributes, int result, IShellItem? created) =>
            Add(FileStepKind.CreateFolder, folder, result, created);

        public void StartOperations() { }
        public void FinishOperations(int result) { }
        public void PreRenameItem(uint flags, IShellItem item, string? newName) { }
        public void PreMoveItem(uint flags, IShellItem item, IShellItem folder, string? newName) { }
        public void PreCopyItem(uint flags, IShellItem item, IShellItem folder, string? newName) { }
        public void PreDeleteItem(uint flags, IShellItem item) { }
        public void PreNewItem(uint flags, IShellItem folder, string? newName) { }
        public void UpdateProgress(uint total, uint done) { }
        public void ResetTimer() { }
        public void PauseTimer() { }
        public void ResumeTimer() { }

        private void Add(FileStepKind kind, IShellItem item, int result, IShellItem? created)
        {
            // Skipped items report success codes such as COPYENGINE_S_USER_IGNORED, but no resulting item.
            var path = created?.Name();
            var succeeded = result >= 0 && (path is not null || kind == FileStepKind.Delete);
            var source = item.Name();
            if (_sources.Contains(source))
                Results.Add(new FileStepResult(kind, source, path, succeeded));
        }
    }
}
