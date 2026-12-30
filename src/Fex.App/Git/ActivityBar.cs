using Avalonia;
using Avalonia.Controls;
using Fex.App.Appearance;

namespace Fex.App.Git;

/// <summary>Shows running git commands and clones above the files, unless the status bar does.</summary>
public sealed class ActivityBar : Border
{
    private readonly Activities _activities;
    private readonly ActivityList _list = new();
    private bool _isElsewhere;

    public ActivityBar(Activities activities)
    {
        _activities = activities;
        BorderThickness = new Thickness(0, 0, 0, 1);
        this.Themed(BackgroundProperty, "Bar").Themed(BorderBrushProperty, "Line");
        Child = _list;
        IsVisible = false;
        activities.Changed += Update;
    }

    /// <summary>The status bar shows them.</summary>
    public bool IsElsewhere
    {
        get => _isElsewhere;
        set
        {
            _isElsewhere = value;
            Update();
        }
    }

    internal IEnumerable<string> Texts => IsVisible ? _list.Texts : [];

    internal IEnumerable<Button> CancelButtons => _list.CancelButtons;

    private void Update()
    {
        IsVisible = !_isElsewhere && _activities.Running.Count > 0;
        _list.Show(_activities.Running);
    }
}
