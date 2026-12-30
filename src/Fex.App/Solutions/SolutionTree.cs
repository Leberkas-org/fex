using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Fex.App.Appearance;
using Fex.Core.Solutions;

namespace Fex.App.Solutions;

/// <summary>The projects of a solution with what they use.</summary>
public sealed class SolutionTree : ListBox
{
    /// <summary>Below this width, the names need the room of the kinds, which icons show as well.</summary>
    private const double WidthForTypes = 300;

    private readonly AvaloniaList<SolutionRow> _rows = [];
    private SolutionRow? _pressed;

    public SolutionTree()
    {
        Classes.Add("navigation");
        SelectionMode = SelectionMode.Single;

        // Reading the solution again must not move it.
        AutoScrollToSelectedItem = false;
        AutomationProperties.SetName(this, "Projects");
        ItemTemplate = new FuncDataTemplate<SolutionRow>((row, _) => row is null ? null : new RowView(row, this));
        ItemsSource = _rows;

        // A row that is unfolded draws a new arrow, so the release of the button no longer tells where it was pressed.
        AddHandler(PointerPressedEvent, (_, e) => _pressed =
            (e.Source as Visual)?.FindAncestorOfType<Arrow>(includeSelf: true) is null ? (e.Source as StyledElement)?.DataContext as SolutionRow : null,
            RoutingStrategies.Tunnel);

        // The rows would take Enter for themselves.
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
    }

    protected override Type StyleKeyOverride => typeof(ListBox);

    public IReadOnlyList<SolutionRow> Rows => _rows;

    /// <summary>The user wants to fold or unfold a row.</summary>
    public event Action<SolutionRow>? ToggleRequested;

    public event Action<SolutionProject>? ProjectChosen;

    /// <summary>Changes only the rows that are different, so that the others keep their place and the focus.</summary>
    public void Show(IReadOnlyList<SolutionRow> rows)
    {
        var selected = (SelectedItem as SolutionRow)?.Key;
        var (start, end) = (0, 0);
        var least = Math.Min(_rows.Count, rows.Count);
        while (start < least && IsSame(_rows[start], rows[start]))
            start++;
        while (end < least - start && IsSame(_rows[^(end + 1)], rows[^(end + 1)]))
            end++;
        for (var i = 0; i < start; i++)
            _rows[i].Take(rows[i]);
        for (var i = 1; i <= end; i++)
            _rows[^i].Take(rows[^i]);
        if (_rows.Count > start + end)
            _rows.RemoveRange(start, _rows.Count - start - end);
        if (rows.Count > start + end)
            _rows.InsertRange(start, rows.Skip(start).Take(rows.Count - start - end));
        if (selected is not null && (SelectedItem as SolutionRow)?.Key != selected)
            SelectedItem = _rows.FirstOrDefault(r => r.Key == selected);
    }

    private static bool IsSame(SolutionRow a, SolutionRow b) => a.Key == b.Key && a.Depth == b.Depth;

    private void Choose(SolutionRow row)
    {
        if (row.Project is { } project)
            ProjectChosen?.Invoke(project);
        else if (row.Text.CanExpand)
            ToggleRequested?.Invoke(row);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.InitialPressMouseButton == MouseButton.Left && (e.Source as StyledElement)?.DataContext is SolutionRow row
            && row == _pressed)
            Choose(row);
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        // A screen reader or the Tab key can move the focus to a row without selecting it.
        var row = (e.Source as Visual)?.FindAncestorOfType<Row>(includeSelf: true)?.Shown ?? SelectedItem as SolutionRow;
        if (row is null || e.KeyModifiers != KeyModifiers.None)
            return;
        switch (e.Key)
        {
            case Key.Enter:
                Choose(row);
                break;
            case Key.Right when row.Text is { CanExpand: true, IsExpanded: false }:
            case Key.Left when row.Text.IsExpanded:
                ToggleRequested?.Invoke(row);
                break;
            case Key.Right when row.Text.IsExpanded:
                Select(_rows.IndexOf(row) + 1);
                break;
            case Key.Left when row.Depth > 0:
                var index = _rows.IndexOf(row);
                while (index > 0 && _rows[index].Depth >= row.Depth)
                    index--;
                Select(index);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>Selects a row where the user can see it.</summary>
    public void Select(int index)
    {
        if (index < 0 || index >= _rows.Count)
            return;
        var hadFocus = IsKeyboardFocusWithin;
        SelectedIndex = index;
        ScrollIntoView(index);
        if (hadFocus)
            ContainerFromIndex(index)?.Focus();
    }

    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) => new Row(this);

    protected override bool NeedsContainerOverride(object? item, int index, out object? recycleKey) => NeedsContainer<Row>(item, out recycleKey);

    private static Control Icon(SolutionRow row)
    {
        var glyph = row.Kind switch
        {
            SolutionRowKind.Folder => "\uE8B7",
            SolutionRowKind.Projects => "\uE8F1",
            SolutionRowKind.Packages or SolutionRowKind.Package => "\uE7B8",
            _ => row.Text.IsProblem ? "\uE7BA" : row.Project?.Kind switch
            {
                ProjectKind.App => "\uE737",
                ProjectKind.Console => "\uE756",
                ProjectKind.Web => "\uE774",
                ProjectKind.Library => "\uE8F1",
                ProjectKind.Tests => "\uE9D5",
                _ => "\uE7C3",
            },
        };
        return Ui.Glyph(glyph, 13);
    }

    /// <summary>Folds and unfolds. Everything else in the row opens it.</summary>
    private sealed class Arrow : Border;

    /// <summary>From left to right. The version gives way if it would leave too little of the name. The tooltip still has it.</summary>
    private sealed class RowPanel(Control title, Control? version) : Panel
    {
        private const double LeastForTitle = 80;

        private bool _hasVersion;

        protected override Size MeasureOverride(Size availableSize)
        {
            var infinite = new Size(double.PositiveInfinity, availableSize.Height);
            foreach (var child in Children)
                child.Measure(infinite);
            var name = title.DesiredSize.Width;
            var left = availableSize.Width - Children.Where(c => c != title && c != version).Sum(c => c.DesiredSize.Width);
            var forVersion = version?.DesiredSize.Width ?? 0;
            _hasVersion = left - forVersion >= Math.Min(name, LeastForTitle);
            title.Measure(new Size(Math.Max(0, Math.Min(name, left - (_hasVersion ? forVersion : 0))), availableSize.Height));
            return new Size(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, Children.Max(c => c.DesiredSize.Height));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var (x, right) = (0.0, finalSize.Width);
            foreach (var child in Children.TakeWhile(c => c != title))
            {
                child.Arrange(new Rect(x, 0, child.DesiredSize.Width, finalSize.Height));
                x += child.DesiredSize.Width;
            }

            foreach (var child in Children.SkipWhile(c => c != title).Skip(1).Reverse())
            {
                var width = child == version && !_hasVersion ? 0 : child.DesiredSize.Width;
                right -= width;
                child.Arrange(new Rect(right, 0, width, finalSize.Height));
            }

            title.Arrange(new Rect(x, 0, Math.Max(0, right - x), finalSize.Height));
            return finalSize;
        }
    }

    private sealed class RowView : Border
    {
        private readonly SolutionRow _row;
        private readonly SolutionTree _tree;

        public RowView(SolutionRow row, SolutionTree tree)
        {
            (_row, _tree) = (row, tree);
            Background = Brushes.Transparent;
            Update();
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            _row.PropertyChanged += OnRowChanged;
            _tree.SizeChanged += OnTreeSize;
            Update();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            _row.PropertyChanged -= OnRowChanged;
            _tree.SizeChanged -= OnTreeSize;
        }

        private void OnRowChanged(object? sender, EventArgs e) => Update();

        private void OnTreeSize(object? sender, SizeChangedEventArgs e)
        {
            if (e.PreviousSize.Width >= WidthForTypes != e.NewSize.Width >= WidthForTypes)
                Update();
        }

        private void Update()
        {
            var text = _row.Text;
            var chevron = Ui.Glyph("\uE974", 9);
            chevron.Opacity = text.CanExpand ? 1 : 0;
            chevron.RenderTransform = text.IsExpanded ? new RotateTransform(90) : null;
            var arrow = new Arrow { Width = 20, Height = 24, Background = Brushes.Transparent, Child = chevron };
            arrow.PointerPressed += (_, e) =>
            {
                if (!text.CanExpand || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                    return;
                e.Handled = true;
                _tree.ToggleRequested?.Invoke(_row);
            };

            var icon = Icon(_row);
            icon.Margin = new Thickness(2, 0, 7, 0);
            var title = new TextBlock
            {
                Text = text.Title, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                FontWeight = text.IsCurrent ? FontWeight.SemiBold : FontWeight.Normal, FontStyle = text.IsConditional ? FontStyle.Italic : FontStyle.Normal,
            };
            var hasRoom = _tree.Bounds.Width >= WidthForTypes;
            var version = text.Version.Length > 0 ? Part(text.Version, 0) : null;

            // With the padding of the list, the scroll bar has room when it becomes wide under the mouse.
            var row = new RowPanel(title, version) { Margin = new Thickness(_row.Depth * 14, 0, 12, 0), ClipToBounds = true, Children = { arrow, icon, title } };
            if (version is not null)
                row.Children.Add(version);
            if (hasRoom && text.IsConditional)
                row.Children.Add(Part("conditional", 0));
            if (hasRoom && text.Type.Length > 0)
                row.Children.Add(Part(text.Type, 46));

            // The whole height, so that the mark is one line at the edge.
            BorderThickness = new Thickness(3, 0, 0, 0);
            if (text.IsCurrent)
                this.Themed(BorderBrushProperty, "Accent");
            else
                BorderBrush = Brushes.Transparent;
            Child = row;
            string?[] hints =
            [
                _row.Kind == SolutionRowKind.Package ? $"{text.Title} {text.Version}" : _row.Project is { Frameworks.Count: > 0 } project ? $"{project.Name}, {string.Join(", ", project.Frameworks)}" : null,
                text.Hint, text.IsConditional ? SolutionTexts.Conditional : null,
            ];
            ToolTip.SetTip(this, string.Join("\n", hints.OfType<string>()) is { Length: > 0 } hint ? hint : null);
            (this.FindAncestorOfType<Row>())?.Describe();

            TextBlock Part(string value, double width)
            {
                var part = new TextBlock
                {
                    Text = value, FontSize = 11, MinWidth = width, MaxWidth = Math.Max(60, _tree.Bounds.Width * 0.45), TextAlignment = TextAlignment.Right,
                    TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
                };

                // Follows the color of the row, which contrast themes change for the selected one.
                if (text.IsProblem && !Palette.Current.IsContrast)
                    part.Themed(TextBlock.ForegroundProperty, "Error");
                else if (!Palette.Current.IsContrast)
                    part.Opacity = 0.75;
                return part;
            }
        }
    }

    /// <summary>Tells screen readers what the drawing shows.</summary>
    internal sealed class Row(SolutionTree tree) : ListBoxItem
    {
        protected override Type StyleKeyOverride => typeof(ListBoxItem);

        internal SolutionRow? Shown => DataContext as SolutionRow;

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == DataContextProperty)
                Describe();
        }

        public void Describe()
        {
            if (Shown is not { } row)
                return;
            var text = row.Text;
            string?[] parts =
            [
                text.Title, row.Kind == SolutionRowKind.Folder ? $"solution folder, {text.Version} projects" : null,
                text.Type.Length > 0 && text.Type == "unknown" ? "unknown kind" : text.Type,
                row.Kind == SolutionRowKind.Folder ? null : row.Kind is SolutionRowKind.Project or SolutionRowKind.Package && text.Version == "unknown" ? "unknown version" : text.Version,
                text.IsConditional ? "conditional" : null, text.IsCurrent ? "contains the open folder" : null,
            ];
            AutomationProperties.SetName(this, string.Join(", ", parts.Where(p => !string.IsNullOrEmpty(p))));
            AutomationProperties.SetHelpText(this, $"Level {row.Depth + 1}{(text.IsProblem ? ". " + text.Hint : "")}");
        }

        public void Toggle()
        {
            if (Shown is { } row)
                tree.ToggleRequested?.Invoke(row);
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new RowPeer(this);
    }

    private sealed class RowPeer(Row owner) : ListItemAutomationPeer(owner), IExpandCollapseProvider
    {
        private SolutionRowText? Text => owner.Shown?.Text;

        public ExpandCollapseState ExpandCollapseState => Text switch
        {
            { CanExpand: true, IsExpanded: true } => ExpandCollapseState.Expanded,
            { CanExpand: true } => ExpandCollapseState.Collapsed,
            _ => ExpandCollapseState.LeafNode,
        };

        public bool ShowsMenu => false;

        public void Expand()
        {
            if (Text is { CanExpand: true, IsExpanded: false })
                owner.Toggle();
        }

        public void Collapse()
        {
            if (Text is { IsExpanded: true })
                owner.Toggle();
        }
    }
}
