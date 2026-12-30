using System.Text.Json.Serialization;
using Fex.Core.Files;
using Fex.Core.Sessions;
using Fex.Core.StatusBar;

namespace Fex.Core.Settings;

public enum FolderViewMode
{
    ExtraLargeIcons,
    LargeIcons,
    MediumIcons,
    SmallIcons,
    List,
    Details,
    Tiles,
}

/// <param name="Columns">Details columns from left to right with their widths; empty for the defaults.</param>
public sealed record FolderView(FolderViewMode Mode, SortColumn SortColumn, bool Descending, IReadOnlyList<ColumnWidth> Columns)
{
    public static FolderView Default { get; } = new(FolderViewMode.Details, SortColumn.Name, false, []);

    [JsonIgnore]
    public FolderSort Sort => new(SortColumn, Descending);
}

public sealed record ColumnWidth(SortColumn Column, double Width);

/// <summary>The two views of a repository.</summary>
public enum RepositoryView
{
    History,
    Changes,
}

public sealed record AppSettings
{
    public double WindowWidth { get; init; } = 1100;
    public double WindowHeight { get; init; } = 700;
    public bool IsMaximized { get; init; }
    public double NavigationPaneWidth { get; init; } = 220;
    public double PreviewPaneWidth { get; init; } = 320;
    public bool ShowPreviewPane { get; init; }
    public bool ShowHiddenItems { get; init; }
    public bool ShowExtensions { get; init; } = true;
    public RepositoryView RepositoryView { get; init; }

    /// <summary>The user has last chosen the solution. The other views are shown where there is none.</summary>
    public bool PrefersSolution { get; init; }

    public StatusBarOptions StatusBar { get; init; } = new();

    /// <summary>Whether pictures may be requested from Gravatar. Null until the user has decided.</summary>
    public bool? ProfilePictures { get; init; }

    /// <summary>Roots of the repositories whose hooks the user always allows.</summary>
    public IReadOnlyList<string> HookRepositories { get; init; } = [];

    /// <summary>Whether the menu of the taskbar icon shows the Quick access folders.</summary>
    public bool ShowJumpList { get; init; } = true;

    /// <summary>Paths of pinned folders the user has removed from that menu. Windows forgets them.</summary>
    public IReadOnlyList<string> JumpListHidden { get; init; } = [];

    /// <summary>Paths of the Quick access folders. Null until the app has started once.</summary>
    public IReadOnlyList<string>? Pins { get; init; }
}

/// <summary>Remembered views by address, least recently changed first.</summary>
public sealed record FolderViews
{
    public IReadOnlyList<SavedView> Views { get; init; } = [];
}

public sealed record SavedView(string Address, FolderView View);

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(FolderViews))]
[JsonSerializable(typeof(SavedSession))]
internal sealed partial class SettingsJson : JsonSerializerContext;
