using Fex.Core.Folders;
using Fex.Core.Locations;

namespace Fex.App.Tests;

/// <summary>Holds up reading one folder, as a slow network share would.</summary>
public sealed class GatedReader(IFolderReader inner) : IFolderReader
{
    private readonly ManualResetEventSlim _gate = new();
    private Location? _slow;
    private bool _afterFirstBatch;
    private int _reads;

    /// <summary>How often the slow folder was read.</summary>
    public int Reads => Volatile.Read(ref _reads);

    public void Close(Location slow, bool afterFirstBatch) => (_slow, _afterFirstBatch) = (slow, afterFirstBatch);

    public void Open() => _gate.Set();

    public IEnumerable<IReadOnlyList<FolderItem>> Read(Location location, CancellationToken cancellation)
    {
        var isSlow = location.Equals(_slow);
        if (isSlow)
            Interlocked.Increment(ref _reads);
        if (isSlow && !_afterFirstBatch)
            _gate.Wait(CancellationToken.None);
        foreach (var batch in inner.Read(location, cancellation))
        {
            yield return batch;
            if (isSlow)
                _gate.Wait(CancellationToken.None);
        }
    }
}
