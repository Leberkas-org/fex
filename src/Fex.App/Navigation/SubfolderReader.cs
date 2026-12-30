using Fex.Core.Files;
using Fex.Core.Settings;

namespace Fex.App.Navigation;

/// <summary>Subfolders for menus and the folder tree, in the usual order.</summary>
public sealed class SubfolderReader(IFolderReader reader, ItemArranger arranger, DeviceThreads threads, SettingsStore settings)
{
    public Task<IReadOnlyList<FolderItem>> Read(Location location) => threads.Run(location, () =>
    {
        var showHidden = settings.Current.ShowHiddenItems;
        var folders = reader.Read(location, CancellationToken.None).SelectMany(b => b).Where(i => i.IsFolder)
            .GroupBy(i => i.Name).Select(g => g.Last());
        return (IReadOnlyList<FolderItem>)arranger.Arrange(folders, Arrangement.Default with { ShowHidden = showHidden });
    });
}
