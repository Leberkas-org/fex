using Fex.Core.Shell;

namespace Fex.App.Services;

/// <summary>Whether the external editor is installed, for all windows. Belongs to the UI thread.</summary>
public sealed class EditorSearch(IExternalEditor editor, Action<Action> post)
{
    private bool _isSearching;

    /// <summary>Null while it is not installed, or not found yet.</summary>
    public string? Program { get; private set; }

    public event Action? Changed;

    /// <summary>Looks again in the background, because the user may have installed or removed it.</summary>
    public void Start()
    {
        if (_isSearching)
            return;
        _isSearching = true;
        Task.Run(editor.Find).ContinueWith(task => post(() =>
        {
            _isSearching = false;
            var program = task.IsCompletedSuccessfully ? task.Result : null;
            if (program == Program)
                return;
            Program = program;
            Changed?.Invoke();
        }), TaskScheduler.Default);
    }
}
