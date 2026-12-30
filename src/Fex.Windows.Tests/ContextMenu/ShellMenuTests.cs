using Fex.Core.ContextMenu;
using Fex.Core.Tests;
using Fex.Windows.ContextMenu;
using Fex.Windows.Interop;

namespace Fex.Windows.Tests.ContextMenu;

/// <summary>Builds menus without ever showing one.</summary>
public sealed class ShellMenuTests : IDisposable
{
    private const uint ByPosition = 0x400, Separator = 0x800;

    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private static List<uint> Ids(nint menu) =>
        [.. Enumerable.Range(0, Native.GetMenuItemCount(menu)).Select(i => Native.GetMenuItemID(menu, i))];

    private static List<uint> IdsAfter(PinEntry pin, params string[] verbs)
    {
        var menu = Native.CreatePopupMenu();
        try
        {
            for (var i = 0; i < verbs.Length; i++)
                Assert.NotEqual(0, Native.InsertMenuW(menu, (uint)i, ByPosition, (nuint)(i + 1), verbs[i]));
            ShellMenu.SetPinEntry(menu, id => verbs[id - 1], pin);
            return Ids(menu);
        }
        finally
        {
            _ = Native.DestroyMenu(menu);
        }
    }

    [Fact]
    public void Own_entry_takes_the_place_of_the_windows_one()
    {
        Assert.Equal([1, ShellMenu.PinId, 3], IdsAfter(PinEntry.Pin, "open", "pintohome", "properties"));
        Assert.Equal([1, ShellMenu.PinId, 3], IdsAfter(PinEntry.Unpin, "open", "PinToHome", "properties"));
        Assert.Equal([1, 3], IdsAfter(PinEntry.None, "open", "pintohome", "properties"));
    }

    [Fact]
    public void Own_entry_is_added_above_properties_if_windows_has_none()
    {
        Assert.Equal([1, ShellMenu.PinId, 0, 2], IdsAfter(PinEntry.Pin, "paste", "properties"));
        Assert.Equal([1, 2], IdsAfter(PinEntry.None, "paste", "properties"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Real_menus_have_only_the_own_entry(bool background)
    {
        var folder = _temp.Folder("folder");

        var (own, verbs) = await ShellThread.Run("test menu", () =>
        {
            var menu = background ? ShellMenu.ForBackground(folder, 0) : ShellMenu.ForItems([folder.Path]);
            var handle = Native.CreatePopupMenu();
            try
            {
                ShellMenu.Fill(handle, menu, extended: false, PinEntry.Pin);
                var ids = Ids(handle);
                return (ids.Count(i => i == ShellMenu.PinId),
                    ids.Where(i => i is > 0 and < ShellMenu.PinId).Select(i => ShellMenu.VerbOf(menu, i)).ToList());
            }
            finally
            {
                _ = Native.DestroyMenu(handle);
            }
        });

        Assert.Equal(1, own);
        Assert.Contains("properties", verbs);
        Assert.DoesNotContain("pintohome", verbs);
    }

    [Fact]
    public async Task Preparing_finishes_and_menus_still_work_afterwards()
    {
        await new ShellMenu().Prepare().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        await Real_menus_have_only_the_own_entry(background: false);
    }

    [Fact]
    public void Own_menu_has_only_commands_of_the_app()
    {
        Assert.Equal(
            [ShellMenuCommand.Open, ShellMenuCommand.Cut, ShellMenuCommand.Copy, ShellMenuCommand.Rename, ShellMenuCommand.Delete],
            Commands(ShellMenu.BuildOwnMenu(isBackground: false, PinEntry.None)));
        Assert.Equal([ShellMenuCommand.Paste, ShellMenuCommand.None], Commands(ShellMenu.BuildOwnMenu(isBackground: true, PinEntry.Pin)));

        // The entry for pinning has the first identifier, like in the full menu.
        static List<ShellMenuCommand> Commands(nint menu)
        {
            var commands = Ids(menu).Where(i => i != 0).Select(i => (ShellMenuCommand)(i - ShellMenu.PinId)).ToList();
            _ = Native.DestroyMenu(menu);
            return commands;
        }
    }

    [Fact]
    public async Task Holding_shift_adds_entries_and_several_items_share_a_menu()
    {
        var folder = _temp.Folder("folder");
        var files = new[] { _temp.File("a.txt"), _temp.File("b.txt") };

        var (normal, extended, several) = await ShellThread.Run("test menu", () =>
            (Verbs([folder.Path], false), Verbs([folder.Path], true), Verbs(files, false)));

        Assert.NotEmpty(extended.Except(normal));
        Assert.Contains("copy", several);
        Assert.Contains("delete", several);

        static List<string?> Verbs(IReadOnlyList<string> paths, bool isExtended)
        {
            var menu = ShellMenu.ForItems(paths);
            var handle = Native.CreatePopupMenu();
            try
            {
                ShellMenu.Fill(handle, menu, isExtended, PinEntry.None);
                return [.. Ids(handle).Where(i => i is > 0 and < ShellMenu.PinId).Select(i => ShellMenu.VerbOf(menu, i)).Where(v => v is not null)];
            }
            finally
            {
                _ = Native.DestroyMenu(handle);
            }
        }
    }
}
