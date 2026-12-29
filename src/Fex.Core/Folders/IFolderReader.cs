using Fex.Core.Locations;

namespace Fex.Core.Folders;

public interface IFolderReader
{
    /// <summary>
    /// Reads a location in batches. Blocks the calling thread, possibly for long on network locations.
    /// An item with the name of an earlier one replaces it.
    /// </summary>
    /// <exception cref="FolderUnavailableException">The location cannot be read.</exception>
    IEnumerable<IReadOnlyList<FolderItem>> Read(Location location, CancellationToken cancellation);
}
