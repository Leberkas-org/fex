using System.Text.Json.Serialization;
using Fex.Core.Folders;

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
internal sealed partial class SettingsJson : JsonSerializerContext;
