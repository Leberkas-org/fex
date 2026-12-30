using Avalonia.Input;
using Fex.Core.Settings;

namespace Fex.App.Windows;

public enum AppCommand
{
    Rename,
    NewFolder,
    Copy,
    Cut,
    Paste,
    Undo,
    Delete,
    DeletePermanently,
    CopyAsPath,
    Properties,
    Back,
    Forward,
    Up,
    Open,
    Refresh,
    EditAddress,
    Filter,
    Cancel,
    NewTab,
    CloseTab,
    NewWindow,
    NextTab,
    PreviousTab,
    GoToTab,
    SelectAll,
    SetView,
    TogglePreview,
    FullScreen,
    Settings,
}

/// <param name="Argument">Tab number or view, depending on the command.</param>
/// <param name="IsForText">The key also edits text, so it is left alone while a text field has the focus.</param>
public sealed record Shortcut(Key Key, KeyModifiers Modifiers, AppCommand Command, int Argument = 0, bool IsForText = false);

/// <summary>Every keyboard shortcut of the app. Keys that only move within the file list are handled there.</summary>
public static class Shortcuts
{
    private const KeyModifiers None = KeyModifiers.None, Ctrl = KeyModifiers.Control, Alt = KeyModifiers.Alt,
        Shift = KeyModifiers.Shift;

    /// <summary>Views for Ctrl+Shift+1 to 8. Explorer's eighth view, Content, does not exist here; Tiles is closest.</summary>
    private static readonly FolderViewMode[] Views =
    [
        FolderViewMode.ExtraLargeIcons, FolderViewMode.LargeIcons, FolderViewMode.MediumIcons, FolderViewMode.SmallIcons,
        FolderViewMode.List, FolderViewMode.Details, FolderViewMode.Tiles, FolderViewMode.Tiles,
    ];

    public static IReadOnlyList<Shortcut> All { get; } =
    [
        new(Key.F2, None, AppCommand.Rename),
        new(Key.N, Ctrl | Shift, AppCommand.NewFolder),
        new(Key.C, Ctrl, AppCommand.Copy, IsForText: true),
        new(Key.X, Ctrl, AppCommand.Cut, IsForText: true),
        new(Key.V, Ctrl, AppCommand.Paste, IsForText: true),
        new(Key.Z, Ctrl, AppCommand.Undo, IsForText: true),
        new(Key.Delete, None, AppCommand.Delete, IsForText: true),
        new(Key.Delete, Shift, AppCommand.DeletePermanently, IsForText: true),
        new(Key.C, Ctrl | Shift, AppCommand.CopyAsPath, IsForText: true),
        new(Key.Enter, Alt, AppCommand.Properties),

        new(Key.Left, Alt, AppCommand.Back),
        new(Key.Back, None, AppCommand.Back, IsForText: true),
        new(Key.Right, Alt, AppCommand.Forward),
        new(Key.Up, Alt, AppCommand.Up),
        new(Key.Enter, None, AppCommand.Open, IsForText: true),
        new(Key.F5, None, AppCommand.Refresh),
        new(Key.D, Alt, AppCommand.EditAddress),
        new(Key.L, Ctrl, AppCommand.EditAddress),
        new(Key.F, Ctrl, AppCommand.Filter),
        new(Key.E, Ctrl, AppCommand.Filter),
        new(Key.F3, None, AppCommand.Filter),
        new(Key.Escape, None, AppCommand.Cancel, IsForText: true),

        new(Key.T, Ctrl, AppCommand.NewTab),
        new(Key.W, Ctrl, AppCommand.CloseTab),
        new(Key.N, Ctrl, AppCommand.NewWindow),
        new(Key.Tab, Ctrl, AppCommand.NextTab),
        new(Key.Tab, Ctrl | Shift, AppCommand.PreviousTab),
        .. Enumerable.Range(1, 9).Select(i => new Shortcut(Key.D0 + i, Ctrl, AppCommand.GoToTab, i)),

        new(Key.A, Ctrl, AppCommand.SelectAll, IsForText: true),
        .. Views.Select((view, i) => new Shortcut(Key.D1 + i, Ctrl | Shift, AppCommand.SetView, (int)view)),
        new(Key.P, Alt, AppCommand.TogglePreview),
        new(Key.F11, None, AppCommand.FullScreen),
        new(Key.F12, None, AppCommand.Settings),
    ];

    private static readonly Dictionary<(Key, KeyModifiers), Shortcut> ByKey = All.ToDictionary(s => (s.Key, s.Modifiers));

    public static Shortcut? Find(Key key, KeyModifiers modifiers, bool inTextField) =>
        ByKey.TryGetValue((key, modifiers), out var shortcut) && !(inTextField && shortcut.IsForText) ? shortcut : null;
}
