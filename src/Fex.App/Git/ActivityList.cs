using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Fex.App.Appearance;
using Fex.Core.StatusBar;

namespace Fex.App.Git;

/// <summary>One row for each running command, with a way to cancel it.</summary>
public sealed class ActivityList : StackPanel
{
    internal IEnumerable<string> Texts => Children.Where(r => r.IsVisible).Select(r => ((Row)r).Text);

    internal IEnumerable<Button> CancelButtons => Children.OfType<Row>().Where(r => r.IsVisible && r.Cancel.IsVisible).Select(r => r.Cancel);

    public void Show(IReadOnlyList<Activity> activities)
    {
        while (Children.Count < activities.Count)
            Children.Add(new Row());
        for (var i = 0; i < Children.Count; i++)
        {
            Children[i].IsVisible = i < activities.Count;
            if (i < activities.Count)
                ((Row)Children[i]).Show(activities[i]);
        }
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

        public void Show(Activity activity)
        {
            var text = activity.Progress.Length == 0 ? $"{activity.Title}..." : $"{activity.Title}: {activity.Progress}";
            _text.Text = text;
            AutomationProperties.SetName(Cancel, $"Cancel {text}");
            _cancel = activity.Cancel;
            Cancel.IsVisible = activity.Cancel is not null;
        }
    }
}
