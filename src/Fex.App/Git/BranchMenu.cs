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
using Fex.Core.Settings;

namespace Fex.App.Git;

/// <summary>What opens below the branch button: branches to switch to, and settings that belong to repositories.</summary>
public sealed class BranchMenu : StackPanel
{
    /// <param name="Reference">Null for a heading.</param>
    internal sealed record Entry(string Text, string? Reference, bool IsCurrent = false);

    private readonly RepositoryState _state;
    private readonly RepositoryCommands _commands;

    public BranchMenu(RepositoryState state, RepositoryCommands commands, SettingsStore settings)
    {
        _state = state;
        _commands = commands;
        Width = 300;
        Spacing = 2;

        Filter = new TextBox { PlaceholderText = "Find a branch", Margin = new Thickness(0, 0, 0, 4) };
        AutomationProperties.SetName(Filter, "Find a branch");
        Filter.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
                ShowBranches();
        };
        Filter.AddHandler(KeyDownEvent, OnFilterKey, RoutingStrategies.Tunnel);

        Branches = new ListBox { MaxHeight = 320, ItemTemplate = new FuncDataTemplate<Entry>((entry, _) => entry is null ? null : Row(entry)) };
        Branches.Classes.Add("rows");
        AutomationProperties.SetName(Branches, "Branches");
        Branches.ContainerPrepared += (_, e) =>
        {
            var entry = Branches.Items[e.Index] as Entry;
            e.Container.IsEnabled = entry?.Reference is not null && (_commands.CanSwitch || entry.IsCurrent);
        };
        Branches.Tapped += (_, e) =>
        {
            if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { } item)
                Choose(Branches.ItemFromContainer(item) as Entry);
        };
        Branches.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter)
                return;
            e.Handled = true;
            Choose(Branches.SelectedItem as Entry);
        }, RoutingStrategies.Tunnel);

        NewBranch = Command("New branch...", null, () => _ = commands.CreateBranch());
        NewBranch.IsEnabled = commands.CanSwitch;
        NewVersion = Command("New version...", null, () => _ = commands.CreateVersion());
        NewVersion.IsEnabled = commands.CanCreateVersion;
        NewTag = Command("New tag...", null, () => _ = commands.CreateTag());
        NewTag.IsEnabled = commands.CanTag;
        var approved = settings.AreHooksApproved(state.Root);
        Hooks = Command("Always run hooks here", approved, () => settings.ApproveHooks(state.Root, !approved));
        var pictures = settings.Current.ProfilePictures == true;
        Pictures = Command("Profile pictures (Gravatar)", pictures, () => settings.Update(s => s with { ProfilePictures = !pictures }));
        ToolTip.SetTip(Pictures, "Sends a hash of each shown author's email address to gravatar.com");
        Children.AddRange(
        [
            Filter, Branches,
            new Border { Height = 1, Margin = new Thickness(0, 4) }.Themed(Border.BackgroundProperty, "Line"),
            NewBranch, NewVersion, NewTag, Hooks, Pictures,
        ]);
        if (state.Origin is { } origin)
            Children.Insert(Children.IndexOf(NewBranch), Origin = OriginEntry(origin));
        ShowBranches();
    }

    internal TextBox Filter { get; }

    internal ListBox Branches { get; }

    /// <summary>Null if the repository has none.</summary>
    internal Button? Origin { get; }

    internal Button NewBranch { get; }

    internal Button NewVersion { get; }

    internal Button NewTag { get; }

    internal Button Hooks { get; }

    internal Button Pictures { get; }

    /// <summary>Something was chosen.</summary>
    public event Action? Finished;

    private Button Command(string text, bool? isOn, Action action)
    {
        var state = new TextBlock { Text = isOn switch { true => "on", false => "off", null => "" }, FontSize = 12 }
            .Themed(TextBlock.ForegroundProperty, "SecondaryText");
        DockPanel.SetDock(state, Dock.Right);
        var button = Ui.FlatButton(new DockPanel { Children = { state, new TextBlock { Text = text } } }, () =>
        {
            Finished?.Invoke();
            action();
        });
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Padding = new Thickness(10, 7);
        AutomationProperties.SetName(button, isOn is null ? text : $"{text}, {state.Text}");
        return button;
    }

    /// <summary>Shows where the repository comes from. A click leads there.</summary>
    private Button OriginEntry(string origin)
    {
        var website = GitAddress.WebsiteOf(origin);
        var text = website is null ? origin : website.Host + Uri.UnescapeDataString(website.AbsolutePath);
        var icon = new TextBlock { Text = "\uE774", FontFamily = Ui.IconFont, FontSize = 14, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(icon, Dock.Left);
        var button = Ui.FlatButton(new DockPanel { Children = { icon, new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis } } }, () =>
        {
            Finished?.Invoke();
            if (website is not null)
                _ = _commands.OpenWebsite(website);
        });
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Padding = new Thickness(10, 7);
        button.IsEnabled = website is not null;
        ToolTip.SetShowOnDisabled(button, true);
        ToolTip.SetTip(button, website is null ? $"Origin: {origin}" : $"Origin: {origin}\nOpens {website.AbsoluteUri} in the browser");
        AutomationProperties.SetName(button, website is null ? $"Origin {text}" : $"Open origin {text} in the browser");
        return button;
    }

    private static Control Row(Entry entry)
    {
        if (entry.Reference is null)
        {
            return new TextBlock { Text = entry.Text, FontSize = 12, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 6, 0, 2) }
                .Themed(TextBlock.ForegroundProperty, "SecondaryText");
        }

        var name = new TextBlock
        {
            Text = entry.IsCurrent ? $"\u2713 {entry.Text}" : entry.Text, FontWeight = entry.IsCurrent ? FontWeight.Bold : FontWeight.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent };
        if (entry.IsCurrent)
        {
            var current = new TextBlock { Text = "current", FontSize = 12 }.Themed(TextBlock.ForegroundProperty, "SecondaryText");
            DockPanel.SetDock(current, Dock.Right);
            row.Children.Add(current);
        }

        row.Children.Add(name);
        ToolTip.SetTip(row, entry.Text);
        return row;
    }

    /// <summary>Remote branches that also exist here would only do the same twice.</summary>
    internal static IReadOnlyList<Entry> Entries(RepositoryState state, string filter)
    {
        var local = state.References.Where(r => r.Kind == GitReferenceKind.Branch).ToList();
        var names = local.Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        var remote = state.References.Where(r => r.Kind == GitReferenceKind.RemoteBranch && !names.Contains(WithoutRemote(r.Name)));
        return [.. Group("Local", local), .. Group("Remote", remote)];

        string WithoutRemote(string name) =>
            state.Remotes.Where(r => name.StartsWith(r + "/", StringComparison.Ordinal)).MaxBy(r => r.Length) is { } owner ? name[(owner.Length + 1)..] : name;

        IEnumerable<Entry> Group(string title, IEnumerable<GitReference> references)
        {
            var found = references.Where(r => r.Name.Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase))
                .Select(r => new Entry(r.Name, r.FullName, r.Kind == GitReferenceKind.Branch && r.Name == state.Head?.Branch))
                .OrderByDescending(e => e.IsCurrent).ThenBy(e => e.Text, StringComparer.CurrentCultureIgnoreCase).ToList();
            return found.Count == 0 ? [] : [new Entry(title, null), .. found];
        }
    }

    private void ShowBranches() => Branches.ItemsSource = Entries(_state, Filter.Text ?? "");

    private void OnFilterKey(object? sender, KeyEventArgs e)
    {
        var first = Branches.Items.OfType<Entry>().FirstOrDefault(b => b.Reference is not null);
        if (e.Key is not (Key.Enter or Key.Down) || first is null)
            return;
        e.Handled = true;
        if (e.Key == Key.Enter)
        {
            Choose(first);
            return;
        }

        Branches.SelectedItem = first;
        (Branches.ContainerFromItem(first) ?? Branches).Focus(NavigationMethod.Directional);
    }

    internal void Choose(Entry? entry)
    {
        if (entry is not { Reference: { } reference })
            return;
        Finished?.Invoke();
        if (!entry.IsCurrent)
            _ = _commands.Switch(reference);
    }
}
