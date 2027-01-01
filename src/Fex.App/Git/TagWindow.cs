using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Fex.App.Appearance;
using Fex.Core.Git;

namespace Fex.App.Git;

/// <param name="Commit">Where the tag will be, whatever happens while the user enters its name.</param>
/// <param name="Remote">Null if there is none, or if the user chooses one of several afterwards.</param>
internal sealed record TagRequest(string Commit, string? Remote, bool CanPush);

internal sealed record TagAnswer(string Name, bool IsPushed);

/// <summary>Asks for the name of a tag, or for a version, and says what will happen. The result is null if the user cancels.</summary>
internal sealed class TagWindow : Window
{
    private readonly TagRequest _request;
    private readonly bool _isVersion;
    private readonly TextBlock _hint = new() { Text = "Uncommitted changes will not be part of this version.", TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly TextBlock _consequence = new() { TextWrapping = TextWrapping.Wrap };

    private TagWindow(TagRequest request, bool isVersion, string title, string label, string text, IEnumerable<Control> explanation)
    {
        (_request, _isVersion) = (request, isVersion);
        Title = title;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Themed(BackgroundProperty, "Content").Themed(ForegroundProperty, "Text");

        Input = new TextBox { Text = text };
        AutomationProperties.SetName(Input, label);
        AutomationProperties.SetLiveSetting(_consequence, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(_hint, AutomationLiveSetting.Polite);
        Push = Button("Create and push", () => Finish(true));
        CreateOnly = Button("Create only", () => Finish(false));
        Push.IsVisible = Push.IsDefault = request.CanPush;
        CreateOnly.IsVisible = !isVersion;
        CreateOnly.IsDefault = !request.CanPush;
        (request.CanPush ? Push : CreateOnly).Classes.Add("primary");
        var cancel = Button("Cancel", () => Close(null));
        cancel.IsCancel = true;

        var content = new StackPanel { Margin = new Thickness(20), Spacing = 12, Children = { new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap }, Input } };
        content.Children.AddRange(explanation);
        content.Children.AddRange(
        [
            _consequence, _hint,
            new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { Push, CreateOnly, cancel },
            },
        ]);
        Content = content;
        Input.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
                Update();
        };
        Update();
        Opened += (_, _) =>
        {
            Input.Focus();
            Input.SelectAll();
        };
    }

    public static TagWindow ForVersion(TagRequest request, VersionHistory history)
    {
        var parts = new List<Control> { new TextBlock { Text = Summary(history), TextWrapping = TextWrapping.Wrap }.Themed(TextBlock.ForegroundProperty, "SecondaryText") };
        var lines = Lines(history.Changes ?? []);
        if (lines.Count > 0)
        {
            var list = new SelectableTextBlock { Text = string.Join('\n', lines), TextWrapping = TextWrapping.Wrap, FontSize = 12 };
            AutomationProperties.SetName(list, "Changes since the latest version");
            parts.Add(new ScrollViewer { Content = list, MaxHeight = 160 });
        }

        return new TagWindow(request, true, "New version", "Version, such as 0.1.0", history.Next.ToString(), parts);
    }

    public static TagWindow ForTag(TagRequest request) => new(request, false, "New tag", "Name of the new tag", "", []);

    internal static string Summary(VersionHistory history)
    {
        if (history.Latest is not { } latest)
            return "There is no version yet.";
        var start = $"The latest version is {latest.TagName}";
        if (history.Changes is not { } changes)
            return $"{start}. This branch does not contain it.";
        if (changes.Count == 0)
            return $"{start}. There are no commits since then.";
        if (changes.All(c => c.Kind == ChangeKind.Unknown))
            return $"{start}. Since then: {Count(changes.Count, "commit")}.";
        if (changes.All(c => c.Kind == ChangeKind.Internal))
            return $"{start}. Since then: {Count(changes.Count, "commit")}, but by their prefixes nothing that users notice.";
        List<string> parts = [];
        Add(ChangeKind.Breaking, "breaking change");
        Add(ChangeKind.Feature, "feature");
        Add(ChangeKind.Fix, "fix", "fixes");
        var others = changes.Count(c => c.Kind is ChangeKind.Internal or ChangeKind.Unknown);
        if (others > 0)
            parts.Add(Count(others, "other commit"));
        var text = parts.Count == 1 ? parts[0] : string.Join(", ", parts.SkipLast(1)) + " and " + parts[^1];
        return $"{start}. Since then: {text}.";

        void Add(ChangeKind kind, string one, string? several = null)
        {
            if (changes.Count(c => c.Kind == kind) is > 0 and var count)
                parts.Add(Count(count, one, several));
        }

        static string Count(int count, string one, string? several = null) => $"{count:N0} {(count == 1 ? one : several ?? one + "s")}";
    }

    /// <summary>What users notice, the most important first.</summary>
    internal static IReadOnlyList<string> Lines(IReadOnlyList<VersionChange> changes)
    {
        const int max = 100;
        var noticed = changes.Where(c => c.Kind is ChangeKind.Breaking or ChangeKind.Feature or ChangeKind.Fix).OrderBy(c => c.Kind).ToList();
        var lines = noticed.Take(max).Select(c => $"{(c.Kind == ChangeKind.Breaking ? "Breaking" : c.Kind.ToString())}: {c.Text}").ToList();
        if (noticed.Count > max)
            lines.Add($"and {noticed.Count - max:N0} more");
        return lines;
    }

    internal TextBox Input { get; }

    internal Button Push { get; }

    internal Button CreateOnly { get; }

    internal string? Consequence => _consequence.Text;

    /// <summary>Whether the hint about uncommitted changes is shown.</summary>
    internal bool HasChanges
    {
        get => _hint.IsVisible;
        set => _hint.IsVisible = value;
    }

    /// <summary>The name of the tag. Null if nothing usable is entered.</summary>
    private string? TagName =>
        _isVersion ? TagVersion.Parse(Input.Text ?? "")?.TagName : string.IsNullOrWhiteSpace(Input.Text) ? null : Input.Text.Trim();

    private static Button Button(string text, Action action)
    {
        var button = new Button { Content = text, MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Click += (_, _) => action();
        return button;
    }

    private void Update()
    {
        var name = TagName;
        Push.IsEnabled = CreateOnly.IsEnabled = name is not null;
        var commit = GitHead.ShortId(_request.Commit);
        _consequence.Text = name switch
        {
            null when _isVersion => "Enter three numbers, such as 0.1.0, or a preview, such as 0.2.0-beta.1.",
            null => $"The tag will be at the commit {commit}.",
            _ when _isVersion => $"Creates {name} at {commit} and pushes it to {_request.Remote}. This may start a release.",
            _ when !_request.CanPush => $"Creates {name} at {commit}.",
            _ => $"Creates {name} at {commit}. Pushing it to {_request.Remote ?? "the remote you choose next"} may start a release.",
        };
    }

    private void Finish(bool isPushed)
    {
        if (TagName is { } name)
            Close(new TagAnswer(name, isPushed));
    }
}
