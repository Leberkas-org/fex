using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Fex.App.Appearance;
using Fex.Core.Git;

namespace Fex.App.Git;

/// <summary>Everything about the selected commit except for the differences in its files.</summary>
public sealed class CommitDetailsView : Border
{
    /// <summary>Each file is a control, so the list has to end somewhere.</summary>
    private const int MaxFiles = 200;

    private static readonly FontFamily CodeFont = new("Cascadia Mono, Consolas");

    private readonly Portraits _portraits;
    private readonly ScrollViewer _scroll;
    private string? _shown;
    private readonly Action<string> _tag;
    private CancellationTokenSource? _loading;
    private bool _canTag;

    /// <param name="tag">Creates a tag at the commit with this id.</param>
    public CommitDetailsView(Portraits portraits, Action<string> tag)
    {
        _portraits = portraits;
        _tag = tag;
        MaxHeight = 230;
        BorderThickness = new Thickness(0, 1, 0, 0);
        this.Themed(BorderBrushProperty, "Line");
        AutomationProperties.SetName(this, "Commit details");
        Child = _scroll = new ScrollViewer();
        IsVisible = false;
    }

    internal string? ShownText { get; private set; }

    /// <summary>Null until a commit is shown.</summary>
    internal Button? TagButton { get; private set; }

    public bool CanTag
    {
        set
        {
            _canTag = value;
            if (TagButton is not null)
                TagButton.IsEnabled = value;
        }
    }

    /// <param name="commit">Null if none is selected.</param>
    public async void Show(GitCommit? commit, RepositoryModel model)
    {
        if (commit?.Id == _shown)
            return;
        _shown = commit?.Id;
        _loading?.Cancel();
        IsVisible = commit is not null;
        if (commit is null)
            return;

        // What the list already knows appears at once.
        Fill(new GitCommitDetails(commit, commit.Subject, [], false));
        _scroll.Offset = default;
        var loading = _loading = new CancellationTokenSource();
        try
        {
            var details = await model.ReadDetails(commit.Id, loading.Token);
            if (_shown == commit.Id && !loading.IsCancellationRequested)
                Fill(details);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e) when (e is GitException or GitMissingException or IOException)
        {
            if (_shown == commit.Id)
                Fill(new GitCommitDetails(commit, $"{commit.Subject}\n\n{e.Message}", [], false));
        }
    }

    private void Fill(GitCommitDetails details)
    {
        var commit = details.Commit;
        var lines = details.Message.Split('\n', 2);
        var portrait = new Portrait(_portraits, commit) { Margin = new Thickness(0, 0, 10, 0) };
        DockPanel.SetDock(portrait, Dock.Left);
        var copy = new Button { Content = "Copy id", FontSize = 12, Padding = new Thickness(6, 1) };
        copy.Classes.Add("flat");
        copy.Click += (_, _) => _ = TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(commit.Id);
        TagButton = new Button { Content = "Tag...", FontSize = 12, Padding = new Thickness(6, 1), IsEnabled = _canTag };
        TagButton.Classes.Add("flat");
        AutomationProperties.SetName(TagButton, "Tag this commit...");
        TagButton.Click += (_, _) => _tag(commit.Id);
        var content = new StackPanel
        {
            Margin = new Thickness(14, 12, 18, 12),
            Spacing = 3,
            Children =
            {
                Block(lines[0], 14, FontWeight.SemiBold),
                new DockPanel
                {
                    Margin = new Thickness(0, 4, 0, 6),
                    Children =
                    {
                        portrait,
                        new StackPanel
                        {
                            Children =
                            {
                                Block($"{commit.Author}, {commit.Date.LocalDateTime.ToString("g", CultureInfo.CurrentCulture)}", brush: "SecondaryText"),
                                new StackPanel
                                {
                                    Orientation = Orientation.Horizontal, Spacing = 6,
                                    Children = { Block(GitHead.ShortId(commit.Id), 12, font: CodeFont, brush: "SecondaryText"), copy, TagButton },
                                },
                            },
                        },
                    },
                },
            },
        };
        var body = lines.Length > 1 ? lines[1].Trim('\n', '\r') : "";
        if (body.Length > 0)
        {
            var text = Block(body);
            text.Margin = new Thickness(0, 0, 0, 8);
            content.Children.Add(text);
        }

        foreach (var change in details.Changes.Take(MaxFiles))
        {
            var kind = Block(change.Kind.ToString(), brush: "SecondaryText");
            kind.Width = 62;
            DockPanel.SetDock(kind, Dock.Left);
            var path = Block(change.OldPath is { } old ? $"{old} -> {change.Path}" : change.Path, 12, font: CodeFont);
            content.Children.Add(new DockPanel { Children = { kind, path } });
        }

        if (details.IsShortened || details.Changes.Count > MaxFiles)
            content.Children.Add(Block($"Only the first {Math.Min(MaxFiles, details.Changes.Count)} files are shown.", brush: "SecondaryText"));

        ShownText = string.Join('\n',
            [details.Message, commit.Author, commit.Id, .. details.Changes.Select(c => $"{c.Kind} {(c.OldPath is { } o ? o + " -> " : "")}{c.Path}")]);
        _scroll.Content = content;
    }

    private static SelectableTextBlock Block(
        string text, double size = 13, FontWeight weight = FontWeight.Normal, FontFamily? font = null, string brush = "Text")
    {
        var block = new SelectableTextBlock { Text = text, FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap }
            .Themed(SelectableTextBlock.ForegroundProperty, brush);
        if (font is not null)
            block.FontFamily = font;
        return block;
    }

    private sealed class Portrait : Control
    {
        private readonly Portraits _portraits;
        private readonly GitCommit _commit;

        public Portrait(Portraits portraits, GitCommit commit)
        {
            _portraits = portraits;
            _commit = commit;
            Width = Height = 36;
            VerticalAlignment = VerticalAlignment.Top;
        }

        public override void Render(DrawingContext context) =>
            _portraits.Draw(context, _commit.Author, _commit.Email, new Point(18, 18), 16, Palette.Current.Line);

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            _portraits.Changed += InvalidateVisual;
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            _portraits.Changed -= InvalidateVisual;
        }
    }
}
