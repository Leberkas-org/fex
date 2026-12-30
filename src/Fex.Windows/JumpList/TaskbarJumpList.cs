using System.Collections.Concurrent;
using Fex.Core.JumpList;
using Fex.Windows.Interop;

namespace Fex.Windows.JumpList;

/// <summary>The Jump List of the running program.</summary>
/// <param name="appId">
/// The Application User Model ID of the program. Null if it has none; Windows then derives one from the program.
/// </param>
public sealed class TaskbarJumpList(string? appId) : IJumpList
{
    private const string GroupName = "Quick access";
    private static readonly Guid ListClass = new("77f10cf0-3db5-4966-b520-b7c54fd35ed6");
    private static readonly Guid CollectionClass = new("2d3468c1-36a7-43b6-ac24-d3f02fd9607a");

    private readonly BlockingCollection<Action> _work = [];
    private readonly Lock _lock = new();
    private Thread? _thread;

    /// <summary>What writes the list. Tests take its place to refuse something.</summary>
    internal Func<ICustomDestinationList> CreateList { get; init; } = NewList;

    public Task Update(ChooseFolders choose)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Add(() =>
        {
            try
            {
                Write(choose);
            }
            catch (Exception)
            {
                // The user has not asked for anything, and the old list still works. The next change tries again.
            }
            finally
            {
                completion.SetResult();
            }
        });

        lock (_lock)
        {
            if (_thread is null)
            {
                // A background thread, so that it never keeps the program alive.
                _thread = new Thread(Work) { Name = "fex jump list", IsBackground = true };
                _thread.SetApartmentState(ApartmentState.STA);
                _thread.Start();
            }
        }

        return completion.Task;
    }

    /// <summary>For uninstalling. Needs a single-threaded apartment.</summary>
    public void Delete() => CreateList().DeleteList(appId);

    private static ICustomDestinationList NewList() =>
        Native.Create<ICustomDestinationList>(ListClass, typeof(ICustomDestinationList).GUID);

    private void Work()
    {
        foreach (var work in _work.GetConsumingEnumerable())
            work();
    }

    private void Write(ChooseFolders choose)
    {
        const int accessDenied = unchecked((int)0x80070005);
        var list = CreateList();
        if (appId is not null)
            list.SetAppID(appId);
        list.BeginList(out var slots, typeof(IObjectArray).GUID, out var removed);
        try
        {
            var folders = choose(PathsOf(removed), (int)slots);
            if (folders.Count > 0)
            {
                var items = Native.Create<IObjectCollection>(CollectionClass, typeof(IObjectCollection).GUID);
                foreach (var folder in folders)
                    items.AddObject(FolderLink.To(folder, Environment.ProcessPath!));

                // A privacy setting can forbid groups. The rest of the list is still to be written.
                var result = list.AppendCategory(GroupName, items);
                if (result != accessDenied)
                    Native.Check(result);
            }

            list.CommitList();
        }
        catch
        {
            list.AbortList();
            throw;
        }
    }

    private static List<string> PathsOf(IObjectArray items)
    {
        var paths = new List<string>();
        for (var i = 0u; i < items.GetCount(); i++)
        {
            items.GetAt(i, FolderLink.Id, out var link);
            paths.Add(FolderLink.PathOf(link));
        }

        return paths;
    }
}
