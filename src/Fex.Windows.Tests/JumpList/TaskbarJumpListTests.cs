using System.Diagnostics;
using System.Runtime.InteropServices.Marshalling;
using System.Text;
using Fex.Core.Navigation;
using Fex.Windows.Interop;
using Fex.Windows.JumpList;

namespace Fex.Windows.Tests.JumpList;

/// <summary>Uses an app ID of its own, so that no Jump List of the user is changed.</summary>
public sealed partial class TaskbarJumpListTests : IDisposable
{
    private readonly string _id = $"fex.tests.{Guid.NewGuid():N}";
    private readonly TaskbarJumpList _list;

    public TaskbarJumpListTests() => _list = new TaskbarJumpList(_id);

    public void Dispose() => _list.Delete();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Paths that no other list contains.</summary>
    private FolderLocation Folder(string name) => (FolderLocation)LocationParser.FromPath($@"C:\{_id}\{name}");

    private static async Task<int> Write(TaskbarJumpList list, params FolderLocation[] folders)
    {
        var slots = -1;
        await list.Update((removed, count) =>
        {
            Assert.Empty(removed);
            slots = count;
            return folders;
        }).WaitAsync(TimeSpan.FromSeconds(30), Cancel);
        return slots;
    }

    /// <summary>The names of the folders in the files where Windows keeps all lists, in their order.</summary>
    private string Stored()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Recent\CustomDestinations");
        var start = $"\"C:\\{_id}\\";
        foreach (var file in Directory.GetFiles(folder))
        {
            string text;
            try
            {
                // The texts can start at an odd position.
                var bytes = File.ReadAllBytes(file);
                text = Encoding.Unicode.GetString(bytes) + (bytes.Length > 0 ? Encoding.Unicode.GetString(bytes, 1, bytes.Length - 1) : "");
                if (!text.Contains(start, StringComparison.Ordinal))
                    continue;

                // One byte for one character keeps the order.
                text = Encoding.Latin1.GetString(bytes).Replace("\0", "", StringComparison.Ordinal);
            }
            catch (IOException)
            {
                // Another program writes its list just now.
                continue;
            }

            return string.Concat(text.Split(start).Skip(1).Select(t => t[..t.IndexOf('"', StringComparison.Ordinal)]));
        }

        return "";
    }

    [Fact]
    public async Task Writes_replaces_empties_and_deletes()
    {
        Assert.True(await Write(_list, Folder("a"), Folder("b"), Folder("c")) > 0);
        Assert.Equal("abc", Stored());
        await Write(_list, Folder("c"), Folder("a"));
        Assert.Equal("ca", Stored());
        await Write(_list);
        Assert.Equal("", Stored());
        await Write(_list, Folder("d"));
        Assert.Equal("d", Stored());
        _list.Delete();
        Assert.Equal("", Stored());

        // There is nothing left to delete, which is no error.
        _list.Delete();
    }

    [Fact]
    public async Task Updates_run_in_their_order()
    {
        var order = new List<int>();
        var updates = Enumerable.Range(0, 5).Select(i => _list.Update((_, _) =>
        {
            order.Add(i);
            return [Folder($"{i}")];
        })).ToList();
        await Task.WhenAll(updates).WaitAsync(TimeSpan.FromSeconds(30), Cancel);
        Assert.Equal([0, 1, 2, 3, 4], order);
        Assert.Equal("4", Stored());
    }

    [Fact]
    public async Task Unreachable_and_missing_folders_cause_no_delay()
    {
        await Write(_list);
        var watch = Stopwatch.StartNew();

        // Windows remembers for a while which servers do not answer, so every run asks another one.
        var server = $@"\\198.51.100.{Random.Shared.Next(1, 255)}\share\folder";
        await Write(_list, (FolderLocation)LocationParser.FromPath(server), Folder("a"));

        // Waiting for the server would take 21 seconds.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), $"{watch.Elapsed}");
        Assert.Equal("a", Stored());
    }

    [Fact]
    public async Task Failed_update_keeps_the_list_and_the_next_one_works()
    {
        await Write(_list, Folder("a"));
        await _list.Update((_, _) => throw new InvalidOperationException()).WaitAsync(TimeSpan.FromSeconds(30), Cancel);
        Assert.Equal("a", Stored());
        await Write(_list, Folder("b"));
        Assert.Equal("b", Stored());
    }

    [Theory]
    [InlineData(unchecked((int)0x80070005), "SetAppID BeginList AppendCategory CommitList")]
    [InlineData(unchecked((int)0x80004005), "SetAppID BeginList AppendCategory AbortList")]
    [InlineData(0, "SetAppID BeginList AppendCategory CommitList")]
    public async Task Refused_group_is_committed_and_another_failure_is_not(int result, string calls)
    {
        var (fake, removed) = (new FakeList { Result = result, Removed = Folder("x") }, new List<string>());
        var list = new TaskbarJumpList(_id) { CreateList = () => fake };
        await list.Update((paths, slots) =>
        {
            removed.AddRange(paths);
            Assert.Equal(7, slots);
            return [Folder("a")];
        }).WaitAsync(TimeSpan.FromSeconds(30), Cancel);
        Assert.Equal(calls, string.Join(' ', fake.Calls));
        Assert.Equal([Folder("x").Path], removed);
    }

    [Fact]
    public async Task Program_without_an_id_leaves_it_to_windows()
    {
        var fake = new FakeList();
        await new TaskbarJumpList(null) { CreateList = () => fake }.Update((_, _) => []).WaitAsync(TimeSpan.FromSeconds(30), Cancel);
        Assert.Equal(["BeginList", "CommitList"], fake.Calls);
    }

    /// <summary>Refuses what a policy of Windows would refuse.</summary>
    [GeneratedComClass]
    internal sealed partial class FakeList : ICustomDestinationList
    {
        public int Result { get; init; }

        public List<string> Calls { get; } = [];

        public FolderLocation? Removed { get; init; }

        public void SetAppID(string id) => Calls.Add("SetAppID");

        public void BeginList(out uint slots, in Guid iid, out IObjectArray removed)
        {
            Calls.Add("BeginList");

            // Created here, because it belongs to the thread that uses it.
            var links = Native.Create<IObjectCollection>(new("2d3468c1-36a7-43b6-ac24-d3f02fd9607a"), typeof(IObjectCollection).GUID);
            if (Removed is not null)
                links.AddObject(FolderLink.To(Removed, Environment.ProcessPath!));
            (slots, removed) = (7, links);
        }

        public int AppendCategory(string name, IObjectArray items)
        {
            Assert.Equal("Quick access", name);
            Assert.Equal(1u, items.GetCount());
            Calls.Add("AppendCategory");
            return Result;
        }

        public void AppendKnownCategory(int category) => throw new NotSupportedException();

        public void AddUserTasks(IObjectArray items) => throw new NotSupportedException();

        public void CommitList() => Calls.Add("CommitList");

        public void GetRemovedDestinations(in Guid iid, out IObjectArray removed) => throw new NotSupportedException();

        public void DeleteList(string? id) => throw new NotSupportedException();

        public void AbortList() => Calls.Add("AbortList");
    }
}
