using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Fex.App.Appearance;
using Fex.App.Startup;
using Fex.Core.Git;
using Fex.Core.Settings;

namespace Fex.App.Git;

/// <summary>Shows a repository where otherwise a file is previewed: its history, or its changes with a commit box.</summary>
public sealed class RepositoryPane : Border
{
    private readonly RepositoryModel _model;
    private readonly RepositoryCommands _commands;
    private readonly SettingsStore _settings;
    private readonly SelectableTextBlock _message;
    private readonly ScrollViewer _refusal;
    private readonly DockPanel _content;
    private readonly DockPanel _historyView;
    private readonly TextBlock _conflictTitle = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _conflictText = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) };
    private readonly TextBlock _noCommits;
    private readonly SelectableTextBlock _problem;
    private RepositoryDraft? _draft;

    public RepositoryPane(RepositoryModel model, RepositoryCommands commands, AppServices services)
    {
        _model = model;
        _commands = commands;
        _settings = services.Settings;
        BorderThickness = new Thickness(1, 0, 0, 0);
        this.Themed(BackgroundProperty, "Content").Themed(BorderBrushProperty, "Line");
        AutomationProperties.SetName(this, "Repository");

        HistoryButton = ViewButton("History", RepositoryView.History);
        ChangesButton = ViewButton("Changes", RepositoryView.Changes);
        var views = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(8, 0),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { HistoryButton, ChangesButton } },
        }.Themed(BorderBrushProperty, "Line");

        _conflictTitle.Themed(TextBlock.ForegroundProperty, "Error");
        AbortButton = new Button { Padding = new Thickness(12, 6) };
        AbortButton.Click += (_, _) => _ = _commands.Abort();
        Conflict = Banner(_conflictTitle, _conflictText, AbortButton);
        AutomationProperties.SetLiveSetting(_conflictTitle, AutomationLiveSetting.Assertive);

        AcceptPictures = new Button { Content = "Show pictures", Padding = new Thickness(12, 6) };
        AcceptPictures.Classes.Add("primary");
        AcceptPictures.Click += (_, _) => _settings.Update(s => s with { ProfilePictures = true });
        DeclinePictures = new Button { Content = "No, keep initials", Padding = new Thickness(12, 6) };
        DeclinePictures.Click += (_, _) => _settings.Update(s => s with { ProfilePictures = false });
        Offer = Banner(
            new TextBlock { Text = "Show profile pictures from Gravatar?", FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
            new TextBlock
            {
                Text = "fex sends a hash of each shown author's email address to gravatar.com. Without it you see initials.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8),
            },
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { AcceptPictures, DeclinePictures } })
            .Themed(BackgroundProperty, "Bar");

        _problem = new SelectableTextBlock { Margin = new Thickness(14, 10), TextWrapping = TextWrapping.Wrap }
            .Themed(SelectableTextBlock.ForegroundProperty, "Error");

        History = new HistoryList(services.Portraits);
        History.MoreWanted += model.LoadMore;
        History.SelectionChanged += OnCommitSelected;
        History.Scroll.ScrollChanged += (_, _) =>
        {
            // A hidden list reports that it is at the top.
            if (_draft is not null && History.Scroll.IsEffectivelyVisible)
                _draft.HistoryOffset = History.Scroll.Offset.Y;
        };
        Details = new CommitDetailsView(services.Portraits);
        _noCommits = new TextBlock { Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap }
            .Themed(TextBlock.ForegroundProperty, "SecondaryText");
        DockPanel.SetDock(Details, Dock.Bottom);
        _historyView = new DockPanel { Children = { Details, new Panel { Children = { History.Scroll, _noCommits } } } };

        Changes = new ChangesView(model, commands);
        foreach (var part in new Control[] { views, Conflict, Offer, _problem })
            DockPanel.SetDock(part, Dock.Top);
        _content = new DockPanel { Children = { views, Conflict, Offer, _problem, new Panel { Children = { _historyView, Changes } } } };
        _message = new SelectableTextBlock { Margin = new Thickness(16), TextWrapping = TextWrapping.Wrap }
            .Themed(SelectableTextBlock.ForegroundProperty, "Text");
        _refusal = new ScrollViewer { Content = _message, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, IsVisible = false };
        Child = new Panel { Children = { _content, _refusal } };
        model.Changed += Update;
    }

    internal ToggleButton HistoryButton { get; }

    internal ToggleButton ChangesButton { get; }

    internal HistoryList History { get; }

    internal CommitDetailsView Details { get; }

    internal ChangesView Changes { get; }

    internal Border Offer { get; }

    internal Border Conflict { get; }

    internal string? ConflictTitle => Conflict.IsVisible ? _conflictTitle.Text : null;

    internal Button AbortButton { get; }

    internal Button AcceptPictures { get; }

    internal Button DeclinePictures { get; }

    /// <summary>Shown instead of the views if git refuses the repository.</summary>
    internal string? Message => _content.IsVisible ? _noCommits.IsEffectivelyVisible ? _noCommits.Text : null : _message.Text;

    private ToggleButton ViewButton(string text, RepositoryView view)
    {
        var button = new ToggleButton { Content = text };
        button.Classes.Add("view");
        button.Click += (_, _) =>
        {
            _model.SetView(view);
            Update();
        };
        return button;
    }

    private static Border Banner(params Control[] parts)
    {
        var panel = new StackPanel();
        panel.Children.AddRange(parts);
        return new Border { Padding = new Thickness(14, 10), BorderThickness = new Thickness(0, 0, 0, 1), Child = panel }
            .Themed(BorderBrushProperty, "Line");
    }

    public void Update()
    {
        if (_model.State is not { } state)
        {
            _draft = null;
            return;
        }

        // Even an empty scroll viewer would catch all clicks for what lies below.
        _content.IsVisible = state.Refusal is null;
        _refusal.IsVisible = !_content.IsVisible;
        _message.Text = state.Refusal is { } refusal ? $"Git does not open this repository.\n\n{refusal}" : null;
        var isHistory = _model.View == RepositoryView.History;
        HistoryButton.IsChecked = isHistory;
        ChangesButton.IsChecked = !isHistory;
        ChangesButton.Content = state.Changes is { } changes ? $"Changes ({changes.Count:N0})" : "Changes";
        Offer.IsVisible = isHistory && _settings.Current.ProfilePictures is null && state.History?.Commits.Count > 0;
        _problem.Text = state.Problem;
        _problem.IsVisible = state.Problem is not null;
        UpdateConflict(state);

        var isOther = _draft != _model.Draft;
        _draft = null;
        _historyView.IsVisible = isHistory;
        Changes.IsVisible = !isHistory;
        if (isHistory)
        {
            History.Show(
                state.History ?? GitHistory.Empty, state.References, state.Head, _model.Draft.SelectedCommit,
                isOther ? _model.Draft.HistoryOffset : null);
            _noCommits.Text = state.History is null ? "Reading the history..." : "There are no commits yet.";
            _noCommits.IsVisible = state.History is not { Commits.Count: > 0 } && state.Problem is null;
            Details.Show(History.SelectedIndex is >= 0 and var index ? History.History.Commits[index] : null, _model);
        }

        // Only a history that has loaded has a place to remember.
        if (state.History is not null || !isHistory)
            _draft = _model.Draft;
        Changes.Update();
    }

    private void UpdateConflict(RepositoryState state)
    {
        Conflict.IsVisible = state.Operation != GitOperation.None;
        if (!Conflict.IsVisible)
            return;
        var name = RepositoryCommands.OperationName(state, _model.Draft);
        var files = state.Changes?.Where(c => c.Kind == GitChangeKind.Conflict).Select(c => c.Path).ToList() ?? [];
        var title = _model.Draft.IsFromPull ? "Pull stopped" : $"{char.ToUpperInvariant(name[0])}{name[1..]} unfinished";
        _conflictTitle.Text = files.Count == 0 ? title : $"{title}: {(files.Count == 1 ? "1 file has" : $"{files.Count:N0} files have")} conflicts";
        var operation = state.Operation == GitOperation.Merge ? "merge" : name == "pull" ? "rebase" : name;
        var list = files.Count == 0 ? "" : string.Join("\n", files.Take(5)) + (files.Count > 5 ? $"\nand {files.Count - 5:N0} more" : "") + "\n";
        _conflictText.Text = files.Count == 0
            ? $"Finish the {operation} in a terminal, or abort it."
            : $"{list}Resolve {(files.Count == 1 ? "it" : "them")} in your editor and finish the {operation} in a terminal, or abort the {name}.";
        AbortButton.Content = $"Abort {name}...";
        AbortButton.IsVisible = state.Operation != GitOperation.Patches;
        AbortButton.IsEnabled = _commands.CanAbort;
    }

    private void OnCommitSelected()
    {
        _model.Draft.SelectedCommit = History.SelectedId;
        Details.Show(History.SelectedIndex is >= 0 and var index ? History.History.Commits[index] : null, _model);
    }
}
