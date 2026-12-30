using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Fex.App.Appearance;
using Fex.Core.Navigation;
using Fex.Core.Solutions;

namespace Fex.App.Solutions;

/// <summary>A view of a solution: its projects as a tree, and more about the one that is open.</summary>
public sealed class SolutionPane : DockPanel
{
    private readonly SolutionModel _model;
    private readonly TextBlock _name = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _sdk;
    private readonly SelectableTextBlock _message;
    private readonly StackPanel _details = new() { Spacing = 4 };
    private readonly Border _box;

    /// <summary>What is unfolded in the result of a search. Forgotten with it.</summary>
    private SolutionDraft _found = new();

    private string _search = "";
    private string? _shownPath;
    private bool _isUpdating;
    private double? _offset;

    public SolutionPane(SolutionModel model)
    {
        _model = model;
        AutomationProperties.SetName(this, "Solution");
        Choice = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemTemplate = new FuncDataTemplate<string>((path, _) => path is null ? null : ChoiceRow(path)) };
        AutomationProperties.SetName(Choice, "Solution");
        Choice.SelectionChanged += (_, _) =>
        {
            if (!_isUpdating && Choice.SelectedItem is string path)
                _model.Choose(path);
        };
        _sdk = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) }
            .Themed(TextBlock.ForegroundProperty, "SecondaryText");
        SetDock(_sdk, Dock.Right);
        Search = new TextBox { PlaceholderText = "Find a project or package", Margin = new Thickness(0, 8, 0, 0) };
        AutomationProperties.SetName(Search, "Find a project or package");
        Search.TextChanged += (_, _) => OnSearch();
        var head = new StackPanel
        {
            Margin = new Thickness(14, 10, 14, 6),
            Children = { new DockPanel { Children = { _sdk, new Panel { Children = { _name, Choice } } } }, Search },
        };

        Tree = new SolutionTree();
        Tree.ToggleRequested += Toggle;
        Tree.ProjectChosen += Open;
        Tree.TemplateApplied += (_, e) =>
        {
            Scroll = e.NameScope.Find<ScrollViewer>("PART_ScrollViewer");
            if (Scroll is not null)
                Scroll.ScrollChanged += (_, _) => OnScrolled();
        };
        Tree.LayoutUpdated += (_, _) => RestoreOffset();
        _message = new SelectableTextBlock { Margin = new Thickness(16), TextWrapping = TextWrapping.Wrap }
            .Themed(SelectableTextBlock.ForegroundProperty, "SecondaryText");
        _box = new Border
        {
            BorderThickness = new Thickness(0, 1, 0, 0), MaxHeight = 180, IsVisible = false,
            Child = new ScrollViewer { Content = _details, Padding = new Thickness(14, 10, 18, 10), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
        }.Themed(Border.BorderBrushProperty, "Line");
        SetDock(head, Dock.Top);
        SetDock(_box, Dock.Bottom);
        Children.AddRange([head, _box, new Panel { Children = { Tree, _message } }]);
        model.Changed += Update;
    }

    internal ComboBox Choice { get; }

    internal TextBox Search { get; }

    internal SolutionTree Tree { get; }

    internal ScrollViewer? Scroll { get; private set; }

    internal string? SdkText => _sdk.IsVisible ? _sdk.Text : null;

    internal string? Title => _name.IsVisible ? _name.Text : null;

    internal string? Message => _message.IsVisible ? _message.Text : null;

    /// <summary>What the box below the tree says. Null if it is hidden.</summary>
    internal string? DetailsText => _box.IsVisible
        ? string.Join('\n', _details.Children.OfType<TextBlock>().Select(t => t.Text))
        : null;

    internal IReadOnlyList<Button> Users => [.. _details.Children.OfType<WrapPanel>().SelectMany(p => p.Children).OfType<Button>()];

    /// <summary>The user wants to see the folder of a project.</summary>
    public event Action<Location>? ProjectChosen;

    private static Control ChoiceRow(string path)
    {
        var row = new TextBlock { Text = Path.GetFileNameWithoutExtension(path), TextTrimming = TextTrimming.CharacterEllipsis };
        ToolTip.SetTip(row, path);
        return row;
    }

    private void Update()
    {
        if (_model.State is not { } state)
            return;
        var isOther = _shownPath != state.Path;
        _shownPath = state.Path;
        _isUpdating = true;
        if (isOther)
        {
            _search = Search.Text = "";
            _found = new();
        }

        // Without a name, it would not be clear which solution a parent folder has contributed.
        _name.Text = Path.GetFileNameWithoutExtension(state.Path);
        ToolTip.SetTip(_name, state.Path);
        _name.IsVisible = state.Choices.Count < 2;
        Choice.IsVisible = !_name.IsVisible;
        if (!state.Choices.SequenceEqual(Choice.ItemsSource as IEnumerable<string> ?? []))
            Choice.ItemsSource = state.Choices;
        Choice.SelectedItem = state.Choices.FirstOrDefault(c => c.Equals(state.Path, StringComparison.OrdinalIgnoreCase));
        ToolTip.SetTip(Choice, state.Path);
        _sdk.Text = $"SDK {state.Solution?.SdkVersion}";
        _sdk.IsVisible = state.Solution?.SdkVersion is not null;
        _isUpdating = false;

        ShowRows(isOther);
        UpdateDetails();
        MarkCurrent();
    }

    private void ShowRows(bool isOther = false)
    {
        var state = _model.State!;
        var rows = state.Solution is { Problem: null } solution
            ? SolutionRows.Of(solution, _search.Length > 0 ? _found : _model.Draft, _model.Current, _search)
            : [];
        if (isOther)
            Tree.Show([]);
        if (Tree.Rows.Count == 0 && rows.Count > 0 && _search.Length == 0)
            _offset = _model.Draft.Offset;
        Tree.Show(rows);
        _message.Text = state.Solution switch
        {
            null => "Reading the solution...",
            { Problem: { } problem } => $"This solution cannot be read.\n\n{problem}",
            _ when rows.Count > 0 => null,
            _ when _search.Length > 0 => $"No project or package contains \"{_search}\".",
            _ => "The solution has no projects.",
        };
        _message.IsVisible = _message.Text is not null;
        Search.IsEnabled = state.Solution is { Problem: null };
    }

    // Scrolling

    private void OnScrolled()
    {
        // A hidden tree reports that it is at the top, and so does one that has just been filled.
        if (_offset is null && _search.Length == 0 && Scroll!.IsEffectivelyVisible && _model.State?.Solution is not null && Tree.Rows.Count > 0)
            _model.Draft.Offset = Scroll.Offset.Y;
    }

    private void RestoreOffset()
    {
        if (_offset is not { } offset || Scroll is null || Tree.Rows.Count == 0 || !Scroll.IsEffectivelyVisible)
            return;
        _offset = null;
        Scroll.Offset = new Vector(0, offset);
    }

    // Folding and searching

    private void Toggle(SolutionRow row)
    {
        var draft = _search.Length > 0 ? _found : _model.Draft;

        // A row can start either way, depending on the search. Its opposite is remembered.
        draft.Folded.Remove(row.Key);
        draft.Unfolded.Remove(row.Key);
        (row.Text.IsExpanded ? draft.Folded : draft.Unfolded).Add(row.Key);
        ShowRows();
    }

    private void OnSearch()
    {
        var text = (Search.Text ?? "").Trim();
        if (_isUpdating || text == _search || _model.State is null)
            return;
        var isEnd = text.Length == 0;
        _search = text;
        _found = new();
        ShowRows();
        if (isEnd)
            _offset = _model.Draft.Offset;
        else
            Scroll?.ScrollToHome();
    }

    // The open project

    private SolutionProject? _marked;

    private void MarkCurrent()
    {
        var current = _model.Current;
        if (current?.Path == _marked?.Path)
            return;
        _marked = current;
        if (current is null || Tree.SelectedItem is SolutionRow { Project: { } selected } && selected.Path == current.Path)
            return;
        SelectRow(current);
    }

    private void SelectRow(SolutionProject project)
    {
        var index = Tree.Rows.ToList().FindIndex(r => r.Project?.Path == project.Path);
        if (index < 0)
            return;

        // The place that is remembered for a solution comes first when it appears.
        if (_offset is null)
            Tree.Select(index);
        else
            Tree.SelectedIndex = index;
    }

    private void Open(SolutionProject project)
    {
        if (project is { State: not (ProjectState.Missing or ProjectState.Elsewhere), Folder: { } folder })
            ProjectChosen?.Invoke(LocationParser.FromPath(folder));
    }

    private void OpenUser(SolutionProject project)
    {
        // It would not be visible in a folded folder or beside the result of a search.
        Search.Text = "";
        OnSearch();
        if (_model.State?.Solution is { } solution)
        {
            Unfold(solution.Root);
            ShowRows();
        }

        Open(project);

        bool Unfold(SolutionFolder folder)
        {
            var isInside = folder.Projects.Contains(project.Path, StringComparer.OrdinalIgnoreCase) || folder.Folders.Any(Unfold);
            if (isInside)
                _model.Draft.Folded.Remove(folder.Path);
            return isInside;
        }
    }

    private void UpdateDetails()
    {
        _details.Children.Clear();
        _box.IsVisible = _model.Current is not null;
        if (_model.Current is not { } project)
            return;
        _details.Children.Add(new TextBlock { Text = project.Name, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (project.Problem is { } problem)
            AddText(problem, "Error");
        if (project.State != ProjectState.Read)
            return;
        AddText(project.Frameworks.Count == 0 ? "Unknown .NET version" : string.Join(", ", project.Frameworks), "Text");
        AddText(project.Kind is null ? "Unknown kind" : $"Kind: {SolutionTexts.NameOf(project.Kind)}", "Text");
        var users = _model.State!.Solution!.UsersOf(project);
        AddText(users.Count == 0 ? "Not used by other projects" : "Used by", "SecondaryText");
        if (users.Count == 0)
            return;
        var list = new WrapPanel();
        foreach (var user in users)
        {
            var button = Ui.FlatButton(new TextBlock { Text = user.Name, TextTrimming = TextTrimming.CharacterEllipsis }, () => OpenUser(user));
            button.Padding = new Thickness(6, 3);
            button.Margin = new Thickness(0, 0, 4, 2);
            button.Themed(TemplatedControl.BorderBrushProperty, "Line").BorderThickness = new Thickness(1);
            AutomationProperties.SetName(button, $"Used by {user.Name}");
            list.Children.Add(button);
        }

        _details.Children.Add(list);

        void AddText(string text, string brush) =>
            _details.Children.Add(new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap }.Themed(TextBlock.ForegroundProperty, brush));
    }
}
