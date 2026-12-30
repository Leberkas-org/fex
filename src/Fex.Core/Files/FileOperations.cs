using Akka.Actor;
using Fex.Core.Navigation;

namespace Fex.Core.Files;

/// <summary>Everything the app does to files. Every operation can be undone, except a permanent deletion.</summary>
public interface IFileOperations
{
    Task<FileOperationResult> Run(FileOperationRequest request);

    /// <summary>Reverses the latest operation. The error says why it was not possible.</summary>
    Task<FileOperationResult> Undo();
}

/// <remarks>The operations themselves run side by side; the actor only keeps the journal in order.</remarks>
public sealed class FileOperations(IActorRef operations) : IFileOperations
{
    public Task<FileOperationResult> Run(FileOperationRequest request) =>
        Ask(reply => new OperationsActor.Run(request, reply));

    public Task<FileOperationResult> Undo() => Ask(reply => new OperationsActor.Undo(reply));

    private Task<FileOperationResult> Ask(Func<TaskCompletionSource<FileOperationResult>, object> message)
    {
        // An operation can wait for the user for hours, so there is no time limit as Akka's own Ask would have.
        var reply = new TaskCompletionSource<FileOperationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        operations.Tell(message(reply));
        return reply.Task;
    }
}

/// <summary>File names the way Windows checks and numbers them.</summary>
public static class FileNames
{
    private static readonly string[] Reserved =
    [
        "CON", "PRN", "AUX", "NUL",
        .. Enumerable.Range(1, 9).SelectMany(i => new[] { $"COM{i}", $"LPT{i}" }),
    ];

    /// <summary>Explains why Windows would not accept a name, or returns null.</summary>
    public static string? FindProblem(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Enter a name.";
        if (name.AsSpan().ContainsAny("\\/:*?\"<>|"))
            return "A file name can't contain any of these characters: \\ / : * ? \" < > |";
        if (name.Any(char.IsControl))
            return "A file name can't contain control characters.";
        if (name.Trim() is "." or "..")
            return $"'{name}' is not a valid name.";
        return Reserved.Contains(name.Split('.')[0].Trim(), StringComparer.OrdinalIgnoreCase)
            ? $"'{name}' is reserved by Windows."
            : null;
    }

    /// <summary>"New folder", then "New folder (2)" and so on.</summary>
    /// <param name="extension">Added after the number.</param>
    public static string FirstFree(string name, Func<string, bool> isTaken, string extension = "")
    {
        var candidate = name + extension;
        for (var i = 2; isTaken(candidate); i++)
            candidate = $"{name} ({i}){extension}";
        return candidate;
    }

    /// <summary>
    /// Names for renaming several items at once: "Trip (1).jpg", "Trip (2).jpg". The extension of each item is kept, and
    /// numbers that would lead to a taken name are left out.
    /// </summary>
    public static IReadOnlyList<FileStep> RenameAll(IReadOnlyList<FolderItem> items, string name, Func<string, bool> isTaken)
    {
        var steps = new List<FileStep>();
        var number = 0;
        foreach (var item in items)
        {
            var extension = item.IsFolder ? "" : Path.GetExtension(item.Name);
            string candidate;
            do
                candidate = $"{name} ({++number}){extension}";
            while (isTaken(candidate));
            steps.Add(new FileStep(FileStepKind.Rename, item.Path, Name: candidate));
        }

        return steps;
    }

    /// <summary>Copies next to the original get a new name; everywhere else Windows asks.</summary>
    public static FileOperationRequest Transfer(IReadOnlyList<string> paths, FolderLocation target, bool move)
    {
        var sameFolder = paths.Any(p => string.Equals(Path.GetDirectoryName(p), target.Path, StringComparison.OrdinalIgnoreCase));
        return new FileOperationRequest(
            [.. paths.Select(p => new FileStep(move ? FileStepKind.Move : FileStepKind.Copy, p, target.Path))],
            sameFolder && !move ? FileOperationOptions.KeepBoth : FileOperationOptions.None);
    }
}
