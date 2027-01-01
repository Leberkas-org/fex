using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Fex.App.Appearance;
using Fex.Core.Claude;

namespace Fex.App.Claude;

/// <summary>All sessions in groups. Rows stay the same while their session exists, so an update does not disturb the user.</summary>
internal sealed class SessionList : ScrollViewer
{
    private readonly StackPanel _panel = new();
    private readonly Dictionary<string, SessionRow> _rows = [];
    private readonly TextBlock _empty = new TextBlock { Text = "No session is running.", Margin = new Thickness(8, 8, 8, 10) }.Themed(TextBlock.ForegroundProperty, "SecondaryText");
    private readonly TextBlock _needUser = Heading("Needs you"), _here = Heading(""), _elsewhere = Heading("Elsewhere");
    private SessionGroups? _groups;
    private string _folder = "";
    private bool _isOpen;

    public SessionList()
    {
        Width = 420;
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;
        NotRunning = Ui.FlatButton("", () =>
        {
            _isOpen = !_isOpen;
            Arrange();
        });
        NotRunning.HorizontalAlignment = HorizontalAlignment.Stretch;
        NotRunning.HorizontalContentAlignment = HorizontalAlignment.Left;
        NotRunning.Padding = new Thickness(8, 7);
        NotRunning.Themed(ForegroundProperty, "SecondaryText");
        AutomationProperties.SetName(this, "Claude sessions");
        Content = _panel;
    }

    /// <summary>Without it, the theme has no scroll bars for this type.</summary>
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    public event Action<ClaudeSession>? OpenRequested;

    public event Action<ClaudeSession>? StopRequested;

    public event Action<ClaudeSession>? FolderRequested;

    /// <summary>Opens and closes the group of the same name.</summary>
    internal Button NotRunning { get; }

    /// <summary>What is shown, from top to bottom.</summary>
    internal IEnumerable<SessionRow> Rows => _panel.Children.OfType<SessionRow>();

    internal IEnumerable<string> Texts => _panel.Children.Select(c => c switch
    {
        SessionRow row => row.Session.Name,
        Button button => button.Content as string ?? "",
        TextBlock text => text.Text ?? "",
        _ => "",
    });

    /// <param name="folder">The name of the open folder.</param>
    public void Show(SessionGroups groups, string folder)
    {
        (_groups, _folder) = (groups, folder);
        Arrange();
    }

    public void FocusFirst() => (Rows.Select(r => r.First).FirstOrDefault() ?? NotRunning).Focus();

    private void Arrange()
    {
        if (_groups is not { } groups)
            return;
        List<Control> shown = [];
        if (groups.NeedUser.Count + groups.Here.Count + groups.Elsewhere.Count == 0)
            shown.Add(_empty);
        _here.Text = $"In {_folder}";
        Add(_needUser, groups.NeedUser);
        Add(_here, groups.Here);
        Add(_elsewhere, groups.Elsewhere);
        if (groups.NotRunning.Count > 0)
        {
            NotRunning.Content = $"{(_isOpen ? "\u25BE" : "\u25B8")}  Not running ({groups.NotRunning.Count})";
            AutomationProperties.SetName(NotRunning, $"Not running, {groups.NotRunning.Count}, {(_isOpen ? "expanded" : "collapsed")}");
            shown.Add(NotRunning);
            if (_isOpen)
                shown.AddRange(groups.NotRunning.Select(RowOf));
        }

        foreach (var gone in _rows.Where(r => !shown.Contains(r.Value)).Select(r => r.Key).ToList())
            _rows.Remove(gone);
        if (shown.SequenceEqual(_panel.Children))
            return;

        // A control that is taken out loses the focus, even if it is put in again at another place.
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;
        var had = focused is not null && _panel.IsLogicalAncestorOf(focused);
        _panel.Children.Clear();
        _panel.Children.AddRange(shown);
        if (!had)
            return;
        UpdateLayout();
        if (_panel.IsLogicalAncestorOf(focused!) && focused!.IsEffectivelyVisible)
            focused.Focus(NavigationMethod.Tab);
        else
            FocusFirst();

        void Add(Control heading, IReadOnlyList<ClaudeSession> sessions)
        {
            if (sessions.Count == 0)
                return;
            shown.Add(heading);
            shown.AddRange(sessions.Select(RowOf));
        }
    }

    private SessionRow RowOf(ClaudeSession session)
    {
        if (!_rows.TryGetValue(session.Key, out var row))
        {
            _rows[session.Key] = row = new SessionRow();
            row.OpenRequested += () => OpenRequested?.Invoke(row.Session);
            row.StopRequested += () => StopRequested?.Invoke(row.Session);
            row.FolderRequested += () => FolderRequested?.Invoke(row.Session);
        }

        row.Show(session);
        return row;
    }

    private static TextBlock Heading(string text) =>
        new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(8, 10, 8, 2) }.Themed(TextBlock.ForegroundProperty, "SecondaryText");
}

/// <summary>One session with what can be done with it.</summary>
internal sealed class SessionRow : Grid
{
    private readonly ClaudeMark _mark = new();
    private readonly TextBlock _name = new() { FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _state = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis }.Themed(TextBlock.ForegroundProperty, "SecondaryText");
    private readonly TextBlock _path = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis }.Themed(TextBlock.ForegroundProperty, "SecondaryText");
    private readonly StackPanel _actions = new() { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
    private bool _isAsking;

    public SessionRow()
    {
        ColumnDefinitions = new ColumnDefinitions("14,*,Auto");
        ColumnSpacing = 10;
        Margin = new Thickness(8, 6, 4, 6);
        Tag = new Border
        {
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0), Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "In a terminal", FontSize = 11 }.Themed(TextBlock.ForegroundProperty, "SecondaryText"),
        }.Themed(Border.BorderBrushProperty, "SecondaryText");
        ToolTip.SetTip(Tag, "Not started in the background. fex can show it, but not open or stop it.");
        Folder = Ui.FlatButton(_path, () => FolderRequested?.Invoke());
        Folder.Padding = default;
        Folder.HorizontalAlignment = HorizontalAlignment.Left;
        GoTo = Action("Go to folder", () => FolderRequested?.Invoke());
        Open = Action("Open", () => OpenRequested?.Invoke());
        Stop = Action("Stop", OnStop);
        Confirm = Action("Stop it", () =>
        {
            Ask(false);
            StopRequested?.Invoke();
        });
        Keep = Action("Keep", () => Ask(false));

        DockPanel.SetDock(Tag, Dock.Right);
        var title = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left, Children = { Tag, _name } };
        var texts = new StackPanel { Spacing = 1, Children = { title, _state, Folder } };
        SetColumn(texts, 1);
        SetColumn(_actions, 2);
        _actions.Children.AddRange([GoTo, Open, Stop, Confirm, Keep]);
        Children.AddRange([_mark, texts, _actions]);
    }

    public event Action? OpenRequested;

    public event Action? StopRequested;

    public event Action? FolderRequested;

    public ClaudeSession Session { get; private set; } = null!;

    internal new Border Tag { get; }

    internal Button Folder { get; }

    internal Button GoTo { get; }

    internal Button Open { get; }

    internal Button Stop { get; }

    /// <summary>Only while it asks whether to stop a working session.</summary>
    internal Button Confirm { get; }

    internal Button Keep { get; }

    internal Button First => Session.IsBackground ? _isAsking ? Keep : Open : GoTo;

    internal string StateText => _state.Text ?? "";

    public void Show(ClaudeSession session)
    {
        Session = session;
        _mark.State = session.State;
        _name.Text = session.Name;
        ToolTip.SetTip(_name, session.Name);
        _path.Text = session.Folder;
        ToolTip.SetTip(Folder, $"Go to {session.Folder}");
        Tag.IsVisible = !session.IsBackground;
        foreach (var (button, action) in new[]
            {
                (Folder, "Go to the folder of"), (GoTo, "Go to the folder of"), (Open, "Open"), (Stop, "Stop"), (Confirm, "Really stop"), (Keep, "Do not stop"),
            })
            AutomationProperties.SetName(button, $"{action} {session.Name}");

        // The question is only about a session that is at work.
        Ask(_isAsking && session.State == ClaudeState.Working);
    }

    private void OnStop()
    {
        if (Session.State == ClaudeState.Working)
            Ask(true);
        else
            StopRequested?.Invoke();
    }

    private void Ask(bool isAsking)
    {
        var hadFocus = Stop.IsFocused || Confirm.IsFocused || Keep.IsFocused;
        _isAsking = isAsking;
        var background = Session.IsBackground;
        GoTo.IsVisible = !background;
        Folder.Focusable = background;
        Open.IsVisible = background && !isAsking;
        Stop.IsVisible = background && !isAsking && Session.IsRunning;
        Confirm.IsVisible = Keep.IsVisible = isAsking;
        _state.Text = isAsking ? "Claude is still working. The conversation is kept."
            : Session.WaitingFor is { } reason ? $"{ClaudeMark.NameOf(Session.State)}, {reason}"
            : ClaudeMark.NameOf(Session.State);
        AutomationProperties.SetName(this, $"{Session.Name}, {_state.Text}, {Session.Folder}{(background ? "" : ", in a terminal")}");
        if (hadFocus)
            (isAsking ? Keep : Stop.IsVisible ? Stop : Open).Focus(NavigationMethod.Tab);
    }

    private static Button Action(string text, Action click)
    {
        var button = new Button { Content = text, Padding = new Thickness(10, 5), FontSize = 12 };
        button.Click += (_, _) => click();
        return button;
    }
}
