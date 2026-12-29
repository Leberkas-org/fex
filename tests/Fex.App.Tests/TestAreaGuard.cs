using Fex.Core.Shell;

namespace Fex.App.Tests;

/// <summary>
/// Keeps file operations of tests inside the test's own folder. The tests press Delete in the real app, so a mistake there
/// must never reach other files.
/// </summary>
internal sealed class TestAreaGuard(string root, IFileOperationRunner inner) : IFileOperationRunner
{
    private readonly HashSet<string> _recycled = new(StringComparer.OrdinalIgnoreCase);

    public List<FileStep> Refused { get; } = [];

    public async Task<FileOperationResult> Run(FileOperationRequest request)
    {
        var refused = request.Steps.Where(s => !IsAllowed(s, root, _recycled)).ToList();
        if (refused.Count > 0)
        {
            Refused.AddRange(refused);
            return new FileOperationResult([], true, "Outside of the test folder");
        }

        var result = await inner.Run(request);

        // Undoing a deletion takes items back out of the Recycle Bin, but only those this test has put there.
        foreach (var step in result.Steps.Where(s => s is { Kind: FileStepKind.Delete, Succeeded: true, Result: not null }))
            _recycled.Add(step.Result!);
        return result;
    }

    internal static bool IsAllowed(FileStep step, string root, IReadOnlySet<string> recycled)
    {
        var source = step.Kind == FileStepKind.CreateFolder
            ? IsInside(step.Source, root, orEqual: true)
            : IsInside(step.Source, root, orEqual: false) || (step.Kind == FileStepKind.Move && recycled.Contains(step.Source));
        var needsTarget = step.Kind is FileStepKind.Copy or FileStepKind.Move;
        var target = step.TargetFolder is null ? !needsTarget : IsInside(step.TargetFolder, root, orEqual: true);
        var name = step.Name is null || step.Name.AsSpan().IndexOfAny('\\', '/', ':') < 0;
        return source && target && name;
    }

    private static bool IsInside(string path, string root, bool orEqual)
    {
        if (!Path.IsPathFullyQualified(path))
            return false;
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)
            || (orEqual && path.Equals(root, StringComparison.OrdinalIgnoreCase));
    }
}
