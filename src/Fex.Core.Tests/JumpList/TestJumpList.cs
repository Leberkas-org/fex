using Fex.Core.JumpList;
using Fex.Core.Navigation;

namespace Fex.Core.Tests.JumpList;

/// <summary>Behaves like Windows, as far as the app can see it.</summary>
public sealed class TestJumpList : IJumpList
{
    private readonly Queue<Action> _waiting = new();
    private readonly HashSet<string> _removed = new(StringComparer.OrdinalIgnoreCase);

    public int Slots { get; set; } = 10;

    /// <summary>Updates wait until <see cref="Release"/>.</summary>
    public bool IsHeld { get; set; }

    /// <summary>Windows accepts no new list.</summary>
    public bool IsBroken { get; set; }

    public int Updates { get; private set; }

    public IReadOnlyList<FolderLocation> Shown { get; private set; } = [];

    /// <summary>What the user does with "Remove from this list".</summary>
    public void Remove(string path)
    {
        Assert.Contains(Shown, f => f.Path == path);
        Shown = [.. Shown.Where(f => f.Path != path)];
        _removed.Add(path);
    }

    public Task Update(ChooseFolders choose)
    {
        var completion = new TaskCompletionSource();
        _waiting.Enqueue(() =>
        {
            Updates++;
            if (!IsBroken)
            {
                var shown = choose([.. _removed], Slots);
                Assert.DoesNotContain(shown, f => _removed.Contains(f.Path));
                Assert.True(shown.Count <= Slots);
                Shown = shown;

                // As Windows does after every list it has accepted.
                _removed.Clear();
            }

            completion.SetResult();
        });
        if (!IsHeld)
            Release();
        return completion.Task;
    }

    public void Release()
    {
        while (_waiting.TryDequeue(out var update))
            update();
    }
}
