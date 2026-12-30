using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Fex.App.Appearance;
using Fex.App.Git;
using Fex.App.Solutions;
using Fex.Core.Settings;

namespace Fex.App.Windows;

/// <summary>Shows what a folder belongs to where otherwise a file is previewed: its solution, or its repository.</summary>
public sealed class FolderPane : Border
{
    /// <summary>One view would otherwise replace the other when it is found a moment later.</summary>
    private const int LongestWait = 300;

    /// <summary>For a repository that exists and that the user wants to see, but for which git has not answered yet.</summary>
    private const int LongestWaitForGit = 3000;

    private readonly SolutionModel _solutions;
    private readonly RepositoryModel _repository;
    private readonly RepositoryPane _repositoryPane;
    private readonly SettingsStore _settings;
    private readonly DispatcherTimer _wait = new();
    private long? _waitsSince;
    private View _view;
    private bool _isLate;

    private enum View
    {
        None,
        Solution,
        Repository,
    }

    internal FolderPane(SolutionModel solutions, RepositoryModel repository, RepositoryPane repositoryPane, SettingsStore settings)
    {
        (_solutions, _repository, _repositoryPane, _settings) = (solutions, repository, repositoryPane, settings);
        BorderThickness = new Thickness(1, 0, 0, 0);
        this.Themed(BackgroundProperty, "Content").Themed(BorderBrushProperty, "Line");
        SolutionButton = ViewButton("Solution", s => s with { PrefersSolution = true });
        HistoryButton = ViewButton("History", s => s with { PrefersSolution = false, RepositoryView = RepositoryView.History });
        ChangesButton = ViewButton("Changes", s => s with { PrefersSolution = false, RepositoryView = RepositoryView.Changes });
        var views = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(8, 0),
            Child = new WrapPanel { Children = { SolutionButton, HistoryButton, ChangesButton } },
        }.Themed(BorderBrushProperty, "Line");
        Solution = new SolutionPane(solutions);
        DockPanel.SetDock(views, Dock.Top);
        Child = new DockPanel { Children = { views, new Panel { Children = { Solution, repositoryPane } } } };
        _wait.Tick += (_, _) =>
        {
            _wait.Stop();
            ViewChanged?.Invoke();
        };
        solutions.Changed += () => ViewChanged?.Invoke();
    }

    internal ToggleButton SolutionButton { get; }

    internal ToggleButton HistoryButton { get; }

    internal ToggleButton ChangesButton { get; }

    internal SolutionPane Solution { get; }

    /// <summary>Something else may have to be shown. The window answers with <see cref="Update"/>.</summary>
    public event Action? ViewChanged;

    private ToggleButton ViewButton(string text, Func<AppSettings, AppSettings> choose)
    {
        var button = new ToggleButton { Content = text };
        button.Classes.Add("view");
        button.Click += (_, _) =>
        {
            _isLate = false;
            _settings.Update(choose);

            // The button has changed its look even if the view was chosen already.
            ViewChanged?.Invoke();
        };
        return button;
    }

    /// <param name="isWanted">False if the pane is hidden or shows a file.</param>
    public void Update(bool isWanted)
    {
        _solutions.SetVisible(isWanted);
        _view = isWanted ? Choose() : View.None;
        var (solution, repository) = (_solutions.State, _repository.State);
        IsVisible = _view != View.None;
        Solution.IsVisible = _view == View.Solution;
        _repositoryPane.IsVisible = _view == View.Repository;
        SolutionButton.IsVisible = solution is not null;
        HistoryButton.IsVisible = ChangesButton.IsVisible = repository is not null;
        SolutionButton.IsChecked = _view == View.Solution;
        HistoryButton.IsChecked = _view == View.Repository && _repository.View == RepositoryView.History;
        ChangesButton.IsChecked = _view == View.Repository && _repository.View == RepositoryView.Changes;
        ChangesButton.Content = repository?.Changes is { } changes ? $"Changes ({changes.Count:N0})" : "Changes";

        // A history that is not going to be shown is not read either.
        var isCovered = _view == View.Solution || _settings.Current.PrefersSolution && (solution is not null || !_solutions.IsKnown);
        _repository.SetVisible(isWanted, isCovered);
    }

    private View Choose()
    {
        var (hasSolution, hasRepository) = (_solutions.State is not null, _repository.State is not null);
        if (_solutions.IsKnown && _repository.IsKnown)
        {
            _wait.Stop();
            _waitsSince = null;
        }
        else if (_view == View.None)
        {
            _waitsSince ??= Environment.TickCount64;
            var limit = _repository.IsFound && !_settings.Current.PrefersSolution ? LongestWaitForGit : LongestWait;
            var left = _waitsSince.Value + limit - Environment.TickCount64;
            _wait.Stop();
            if (left > 0)
            {
                _wait.Interval = TimeSpan.FromMilliseconds(left);
                _wait.Start();
                return View.None;
            }
        }

        if (!hasSolution)
            _isLate = false;
        if (hasSolution && (_settings.Current.PrefersSolution || _isLate))
            return View.Solution;
        if (hasRepository)
            return View.Repository;

        // It stays when a repository is found later.
        _isLate = hasSolution && !_repository.IsKnown;
        return hasSolution ? View.Solution : View.None;
    }
}
