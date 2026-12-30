using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Fex.App.Appearance;

namespace Fex.App.Git;

/// <summary>Shows running git commands and clones, with a way to cancel them.</summary>
public sealed class ActivityBar : Border
{
    private readonly RepositoryModel _model;
    private readonly Clones _clones;
    private readonly StackPanel _rows = new();
    private readonly DispatcherTimer _delay;
    private bool _isLong;

    public ActivityBar(RepositoryModel model, Clones clones)
    {
        _model = model;
        _clones = clones;
        BorderThickness = new Thickness(0, 0, 0, 1);
        this.Themed(BackgroundProperty, "Bar").Themed(BorderBrushProperty, "Line");
        Child = _rows;
        IsVisible = false;

        // Commands that end at once should not make the window jump.
        _delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _delay.Tick += (_, _) =>
        {
            _delay.Stop();
            _isLong = true;
            Update();
        };
        model.Changed += Update;
        clones.Changed += Update;
    }

    internal IEnumerable<string> Texts => IsVisible ? _rows.Children.Where(r => r.IsVisible).Select(r => ((Row)r).Text) : [];

    internal IEnumerable<Button> CancelButtons => _rows.Children.OfType<Row>().Where(r => r.IsVisible && r.Cancel.IsVisible).Select(r => r.Cancel);

    private void Update()
    {
        var entries = new List<(string Text, Action? Cancel)>();
        if (_model.State?.Running is { } running)
            entries.Add((WithProgress(running.Title, running.Progress), running.CanCancel ? _model.Cancel : null));
        entries.AddRange(_clones.Running.Select(c => (WithProgress($"Cloning {c.Address.Name}", c.Progress), (Action?)c.Cancel)));

        if (entries.Count == 0)
        {
            _delay.Stop();
            _isLong = false;
        }
        else if (!_isLong && !_delay.IsEnabled)
        {
            _delay.Start();
        }

        IsVisible = _isLong;
        while (_rows.Children.Count < entries.Count)
            _rows.Children.Add(new Row());
        for (var i = 0; i < _rows.Children.Count; i++)
        {
            _rows.Children[i].IsVisible = i < entries.Count;
            if (i < entries.Count)
                ((Row)_rows.Children[i]).Show(entries[i].Text, entries[i].Cancel);
        }
    }

    private static string WithProgress(string title, string progress) => progress.Length == 0 ? $"{title}..." : $"{title}: {progress}";

    public void Close()
    {
        _delay.Stop();
        _model.Changed -= Update;
        _clones.Changed -= Update;
    }

    private sealed class Row : DockPanel
    {
        private readonly TextBlock _text = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        private Action? _cancel;

        public Row()
        {
            Height = 34;
            Margin = new Thickness(14, 0, 8, 0);
            Cancel = Ui.FlatButton("Cancel", () => _cancel?.Invoke());
            Cancel.Padding = new Thickness(12, 5);
            SetDock(Cancel, Dock.Right);
            var progress = new ProgressBar { IsIndeterminate = true, Width = 90, MinWidth = 90, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            SetDock(progress, Dock.Left);
            Children.AddRange([Cancel, progress, _text]);
        }

        public Button Cancel { get; }

        public string Text => _text.Text ?? "";

        public void Show(string text, Action? cancel)
        {
            _text.Text = text;
            AutomationProperties.SetName(Cancel, $"Cancel {text}");
            _cancel = cancel;
            Cancel.IsVisible = cancel is not null;
        }
    }
}
