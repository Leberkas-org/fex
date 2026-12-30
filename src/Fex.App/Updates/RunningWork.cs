namespace Fex.App.Updates;

/// <summary>Counts the file and git operations that must not be interrupted. Belongs to the UI thread.</summary>
public sealed class RunningWork
{
    private int _count;

    public bool IsAny => _count > 0;

    /// <summary>The first operation has started, or the last one has ended.</summary>
    public event Action? Changed;

    public async Task<T> Track<T>(Func<Task<T>> run)
    {
        if (++_count == 1)
            Changed?.Invoke();
        try
        {
            return await run();
        }
        finally
        {
            if (--_count == 0)
                Changed?.Invoke();
        }
    }
}
