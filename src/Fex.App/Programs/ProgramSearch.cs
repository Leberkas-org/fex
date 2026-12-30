using Fex.Core.Programs;

namespace Fex.App.Programs;

/// <summary>Which programs beside the app are installed, for all windows. Belongs to the UI thread.</summary>
public sealed class ProgramSearch(IExternalEditor editor, ITerminal terminal, Action<Action> post)
{
    private bool _isSearching;

    /// <summary>VS Code. Null while it is not installed, or not found yet.</summary>
    public string? Editor { get; private set; }

    /// <summary>Null until the first search has ended.</summary>
    public ConsolePrograms? Console { get; private set; }

    public event Action? Changed;

    /// <summary>Looks again in the background, because the user may have installed or removed something.</summary>
    public void Start()
    {
        if (_isSearching)
            return;
        _isSearching = true;
        Task.Run(() => (Editor: editor.Find(), Console: terminal.Find())).ContinueWith(task => post(() =>
        {
            _isSearching = false;
            var found = task.IsCompletedSuccessfully ? task.Result : (null, null!);
            if (found == (Editor, Console!))
                return;
            (Editor, Console) = found;
            Changed?.Invoke();
        }), TaskScheduler.Default);
    }
}
