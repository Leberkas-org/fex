using Fex.App.Updates;
using Fex.Core.Files;

namespace Fex.App.Files;

internal sealed class TrackedFileOperations(IFileOperations operations, RunningWork work) : IFileOperations
{
    public Task<FileOperationResult> Run(FileOperationRequest request) => work.Track(() => operations.Run(request));

    public Task<FileOperationResult> Undo() => work.Track(operations.Undo);
}
