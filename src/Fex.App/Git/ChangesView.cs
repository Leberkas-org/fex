using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Fex.App.Appearance;
using Fex.Core.Git;

namespace Fex.App.Git;

/// <summary>The changed files with a tick for each, and the message for the next commit.</summary>
public sealed class ChangesView : DockPanel
{
    private readonly RepositoryModel _model;
    private readonly RepositoryCommands _commands;
    private readonly TextBlock _empty;
    private readonly TextBlock _commitText = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private IReadOnlyList<GitChange>? _shown;
    private RepositoryDraft? _draft;
    private bool _isCommitting;

    public ChangesView(RepositoryModel model, RepositoryCommands commands)
    {
        _model = model;
        _commands = commands;
        List = new ListBox { ItemTemplate = new FuncDataTemplate<GitChange>((change, _) => change is null ? null : Row(change)) };
        List.Classes.Add("rows");
        AutomationProperties.SetName(List, "Changed files");
        List.DoubleTapped += (_, e) =>
        {
            if ((e.Source as Visual)?.FindAncestorOfType<CheckBox>(includeSelf: true) is null)
                OpenSelected();
        };
        List.AddHandler(KeyDownEvent, OnListKey, RoutingStrategies.Tunnel);

        _empty = new TextBlock { Margin = new Thickness(16), TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center }
            .Themed(TextBlock.ForegroundProperty, "SecondaryText");

        Message = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 64, MaxHeight = 160 };
        AutomationProperties.SetName(Message, "Commit message");

        // TextChanged comes later. An update in between would put the old text back.
        Message.PropertyChanged += (_, e) =>
        {
            if (e.Property != TextBox.TextProperty)
                return;
            if (_draft is not null)
                _draft.Message = Message.Text ?? "";
            UpdateButton();
        };
        Message.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.Control)
                return;
            e.Handled = true;
            _ = Commit();
        };
        CommitButton = new Button { Content = _commitText, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(14, 7) };
        CommitButton.Classes.Add("primary");
        CommitButton.Click += (_, _) => _ = Commit();

        var compose = new Border
        {
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(14, 12),
            Child = new StackPanel { Spacing = 8, Children = { new TextBlock { Text = "Commit message" }, Message, CommitButton } },
        }.Themed(Border.BorderBrushProperty, "Line");
        SetDock(compose, Dock.Bottom);
        Children.AddRange([compose, new Panel { Children = { List, _empty } }]);
    }

    internal ListBox List { get; }

    internal TextBox Message { get; }

    internal Button CommitButton { get; }

    internal string? CommitText => _commitText.Text;

    internal string? EmptyText => _empty.IsVisible ? _empty.Text : null;

    /// <summary>The user wants to see a file in its folder.</summary>
    public event Action<GitChange>? OpenRequested;

    private IReadOnlyList<GitChange> Ticked =>
        _draft is null ? [] : [.. _model.State?.Changes?.Where(c => !_draft.Unticked.Contains(c.Path)) ?? []];

    public void Update()
    {
        var changes = _model.State?.Changes;
        if (_draft != _model.Draft)
        {
            _shown = null;
            _draft = null;
            Message.Text = _model.Draft.Message;
            _draft = _model.Draft;
        }
        else if (Message.Text != _draft.Message && !(string.IsNullOrEmpty(Message.Text) && _draft.Message.Length == 0))
        {
            Message.Text = _draft.Message;
        }

        if (!ReferenceEquals(changes, _shown))
        {
            // Files that are not in the list any more start with a tick when they come back.
            if (changes is not null)
                _draft.Unticked.IntersectWith(changes.Select(c => c.Path));
            var selected = (List.SelectedItem as GitChange)?.Path;
            _shown = changes;
            List.ItemsSource = changes;
            List.SelectedItem = changes?.FirstOrDefault(c => c.Path == selected);
        }

        _empty.Text = changes is null ? "Looking for changes..." : "There is nothing to commit.";
        _empty.IsVisible = changes is not { Count: > 0 };
        UpdateButton();
    }

    private void UpdateButton()
    {
        var count = Ticked.Count;
        var branch = _model.State?.Head?.Branch is { } name ? $" to {name}" : "";
        _commitText.Text = $"Commit {count:N0} {(count == 1 ? "file" : "files")}{branch}";
        AutomationProperties.SetName(CommitButton, _commitText.Text);
        CommitButton.IsEnabled = count > 0 && !_isCommitting && _commands.CanPull && !string.IsNullOrWhiteSpace(_draft?.Message);
    }

    private async Task Commit()
    {
        UpdateButton();
        if (!CommitButton.IsEnabled)
            return;
        _isCommitting = true;
        UpdateButton();
        try
        {
            await _commands.Commit(Ticked, _draft!.Message);
        }
        finally
        {
            _isCommitting = false;
            Update();
        }
    }

    private Control Row(GitChange change)
    {
        var tick = new CheckBox { IsChecked = _draft?.Unticked.Contains(change.Path) == false, MinWidth = 0, Padding = default, Focusable = false };
        AutomationProperties.SetName(tick, $"{change.Path}, {change.Kind}");
        tick.IsCheckedChanged += (_, _) => Tick(change, tick.IsChecked == true);
        SetDock(tick, Dock.Left);
        var kind = new TextBlock { Text = change.Kind.ToString(), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) }
            .Themed(TextBlock.ForegroundProperty, change.Kind == GitChangeKind.Conflict ? "Error" : "SecondaryText");
        SetDock(kind, Dock.Right);
        var path = new TextBlock
        {
            Text = change.Path, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.PrefixCharacterEllipsis,
            Margin = new Thickness(8, 0, 0, 0),
        };
        var row = new DockPanel { Background = Brushes.Transparent, Height = 30, Children = { tick, kind, path } };
        ToolTip.SetTip(row, change.OldPath is { } old ? $"{old} -> {change.Path}" : change.Path);
        return row;
    }

    private void Tick(GitChange change, bool isTicked)
    {
        if (_draft is null)
            return;
        if (isTicked)
            _draft.Unticked.Remove(change.Path);
        else
            _draft.Unticked.Add(change.Path);
        UpdateButton();
    }

    private void OnListKey(object? sender, KeyEventArgs e)
    {
        if (List.SelectedItem is not GitChange change || e.KeyModifiers != KeyModifiers.None)
            return;
        if (e.Key == Key.Enter)
            OpenSelected();
        else if (e.Key == Key.Space && TickOf(change) is { } tick)
            tick.IsChecked = tick.IsChecked != true;
        else
            return;
        e.Handled = true;
    }

    internal CheckBox? TickOf(GitChange change) => List.ContainerFromItem(change)?.FindDescendantOfType<CheckBox>();

    internal void OpenSelected()
    {
        if (List.SelectedItem is GitChange change)
            OpenRequested?.Invoke(change);
    }
}
