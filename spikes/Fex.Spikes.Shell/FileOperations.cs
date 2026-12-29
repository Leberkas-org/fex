using System.Runtime.InteropServices.Marshalling;

namespace Fex.Spikes.Shell;

internal sealed record Outcome(string Kind, string Source, int Result, string? Created);

[GeneratedComClass]
internal sealed partial class RecordingSink : IFileOperationProgressSink
{
    public List<Outcome> Outcomes { get; } = [];
    public int ProgressCalls { get; private set; }

    private void Add(string kind, IShellItem item, int result, IShellItem? created) =>
        Outcomes.Add(new Outcome(kind, item.Name(), result, created?.Name()));

    public void StartOperations() { }
    public void FinishOperations(int result) { }
    public void PreRenameItem(uint flags, IShellItem item, string? newName) { }
    public void PostRenameItem(uint flags, IShellItem item, string? newName, int result, IShellItem? created) => Add("rename", item, result, created);
    public void PreMoveItem(uint flags, IShellItem item, IShellItem folder, string? newName) { }
    public void PostMoveItem(uint flags, IShellItem item, IShellItem folder, string? newName, int result, IShellItem? created) => Add("move", item, result, created);
    public void PreCopyItem(uint flags, IShellItem item, IShellItem folder, string? newName) { }
    public void PostCopyItem(uint flags, IShellItem item, IShellItem folder, string? newName, int result, IShellItem? created) => Add("copy", item, result, created);
    public void PreDeleteItem(uint flags, IShellItem item) { }
    public void PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? created) => Add("delete", item, result, created);
    public void PreNewItem(uint flags, IShellItem folder, string? newName) { }
    public void PostNewItem(uint flags, IShellItem folder, string? newName, string? template, uint attributes, int result, IShellItem? created) => Add("new", folder, result, created);
    public void UpdateProgress(uint total, uint done) => ProgressCalls++;
    public void ResetTimer() { }
    public void PauseTimer() { }
    public void ResumeTimer() { }
}

internal static class FileOperations
{
    private const uint AllowUndo = 0x40, NoConfirmation = 0x10, Silent = 0x4, NoErrorUi = 0x400, RecycleOnDelete = 0x80000;
    private static readonly Guid Clsid = new("3ad05575-8857-4850-9277-11b85bdb8e09");
    private static readonly Guid Iid = new("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8");

    public static (RecordingSink Sink, int Result, bool Aborted) Perform(uint flags, Action<IFileOperation> queue)
    {
        Native.Check(Native.CoCreateInstance(Clsid, 0, 0x17, Iid, out var pointer));
        var operation = Native.Wrap<IFileOperation>(pointer);
        var sink = new RecordingSink();
        operation.SetOperationFlags(flags);
        var cookie = operation.Advise(sink);
        queue(operation);
        var result = operation.PerformOperations();
        var aborted = operation.GetAnyOperationsAborted() != 0;
        operation.Unadvise(cookie);
        return (sink, result, aborted);
    }

    public static void Check(string root, Checks checks) => Native.RunSta(() =>
    {
        var quiet = AllowUndo | NoConfirmation | Silent | NoErrorUi;
        var source = Directory.CreateDirectory(Path.Combine(root, "source")).FullName;
        var target = Directory.CreateDirectory(Path.Combine(root, "target")).FullName;
        var file = Path.Combine(source, "a.txt");
        File.WriteAllText(file, "original");

        var copy = Perform(quiet, o => o.CopyItem(Native.Item(file), Native.Item(target), null, null));
        checks.That("copy creates the file", File.Exists(Path.Combine(target, "a.txt")));
        checks.That("copy reports the created item", copy.Sink.Outcomes is [{ Kind: "copy", Created: { } c }] && c.EndsWith(@"target\a.txt", StringComparison.OrdinalIgnoreCase));

        var rename = Perform(quiet, o => o.RenameItem(Native.Item(Path.Combine(target, "a.txt")), "b.txt", null));
        checks.That("rename works and is reported", File.Exists(Path.Combine(target, "b.txt")) && rename.Sink.Outcomes is [{ Kind: "rename" }]);

        var created = Perform(quiet, o => o.NewItem(Native.Item(target), 0x10, "New folder", null, null));
        checks.That("new folder works and is reported", Directory.Exists(Path.Combine(target, "New folder")) && created.Sink.Outcomes is [{ Kind: "new" }]);

        // Conflict: the dialog must appear and leave the existing file alone when dismissed.
        var existing = Path.Combine(target, "a.txt");
        File.WriteAllText(existing, "existing");
        string? dialog = null;
        using var stop = new CancellationTokenSource();
        var watcher = Task.Run(() => dialog = DismissOwnDialog(stop.Token));
        var conflict = Perform(AllowUndo, o => o.CopyItem(Native.Item(file), Native.Item(target), null, null));
        stop.Cancel();
        watcher.Wait();
        checks.That($"conflict dialog appears ({dialog})", dialog is not null);
        checks.That("dismissing the dialog aborts and keeps the file", conflict.Aborted && File.ReadAllText(existing) == "existing");

        // Delete to the Recycle Bin and restore from the item the sink reported.
        var deleted = Perform(quiet | RecycleOnDelete, o => o.DeleteItem(Native.Item(file), null));
        var recycled = deleted.Sink.Outcomes is [{ Kind: "delete", Created: { } r }] ? r : null;
        checks.That($"delete moves to the Recycle Bin ({recycled})", !File.Exists(file) && recycled is not null);
        if (recycled is null) return;

        checks.That("Recycle Bin lists the deleted file", Native.RecycleBinEntry(recycled) is not null);

        // Moves the file back by the path the sink reported. The bin's own "undelete" command needs a lookup that took
        // over 2 s in a well-filled bin, and leaves the same small $I record behind as this does.
        var restored = Perform(quiet, o => o.MoveItem(Native.Item(recycled), Native.Item(source), "a.txt", null));
        checks.That("restore brings the file back unchanged", File.Exists(file) && File.ReadAllText(file) == "original");
        checks.That("restore is reported", restored.Sink.Outcomes is [{ Kind: "move" }]);
        checks.That("Recycle Bin no longer lists the file", Native.RecycleBinEntry(recycled) is null);
    });

    private static unsafe string? DismissOwnDialog(CancellationToken stop)
    {
        var text = stackalloc char[256];
        while (!stop.IsCancellationRequested)
        {
            nint window = 0;
            while ((window = Native.FindWindowExW(0, window, null, null)) != 0)
            {
                Native.GetWindowThreadProcessId(window, out var process);
                if (process != Environment.ProcessId || Native.IsWindowVisible(window) == 0) continue;
                var cls = new string(text, 0, Native.GetClassNameW(window, text, 256));
                if (cls is not ("OperationStatusWindow" or "#32770")) continue;
                Thread.Sleep(700);
                var title = new string(text, 0, Native.GetWindowTextW(window, text, 256));
                Native.PostMessageW(window, 0x10, 0, 0);
                return $"{cls}: {title}";
            }
            Thread.Sleep(50);
        }
        return null;
    }
}
