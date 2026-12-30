using System.Runtime.InteropServices;
using Fex.Core.Navigation;
using Fex.Windows.Interop;

namespace Fex.Windows.JumpList;

/// <summary>An entry of the menu: a link that starts the app with a folder. Never touches the folder itself.</summary>
internal static unsafe class FolderLink
{
    public static readonly Guid Id = typeof(IShellLink).GUID;

    /// <summary>Windows shows no longer tooltip.</summary>
    internal const int MaxTooltip = 259;

    /// <summary>The longest path there is, with room for its quotes.</summary>
    private const int MaxArguments = 0x8000 + 8;

    private static readonly Guid LinkClass = new("00021401-0000-0000-c000-000000000046");
    private static readonly PropertyKey Title = new() { Group = new("f29f85e0-4ff9-1068-ab91-08002b27b3d9"), Id = 2 };

    public static IShellLink To(FolderLocation folder, string program)
    {
        var link = Native.Create<IShellLink>(LinkClass, Id);
        link.SetPath(program);
        link.SetArguments(Quote(folder.Path));

        // The end tells folders of the same name apart, and the start is the same for most of them.
        link.SetDescription(folder.Path.Length <= MaxTooltip ? folder.Path : string.Concat("\u2026", folder.Path.AsSpan(folder.Path.Length - MaxTooltip + 1)));
        if (FolderIcon() is var (file, index))
            link.SetIconLocation(file, index);
        SetTitle(link, folder.DisplayName);
        return link;
    }

    public static string PathOf(IShellLink link)
    {
        var buffer = new char[MaxArguments];
        fixed (char* text = buffer)
        {
            link.GetArguments(text, buffer.Length);
            return Unquote(new string(text));
        }
    }

    /// <summary>A backslash in front of a quote would make the quote a part of the argument, so those at the end are doubled.</summary>
    internal static string Quote(string path) => $"\"{path}{new string('\\', TrailingBackslashes(path))}\"";

    internal static string Unquote(string argument)
    {
        var path = argument.Trim('"');
        return path[..^(TrailingBackslashes(path) / 2)];
    }

    private static int TrailingBackslashes(string text) => text.Length - text.TrimEnd('\\').Length;

    internal static string? TitleOf(IShellLink link)
    {
        ((IPropertyStore)link).GetValue(Title, out var value);
        var text = Marshal.PtrToStringUni(value.Text);
        _ = Native.PropVariantClear(ref value);
        return text;
    }

    private static void SetTitle(IShellLink link, string title)
    {
        const ushort text = 31;
        var store = (IPropertyStore)link;
        fixed (char* start = title)
            store.SetValue(Title, new PropertyText { Type = text, Text = (nint)start });
        store.Commit();
    }

    /// <summary>The normal one. That of the folder itself could be on a server that does not answer.</summary>
    private static (string File, int Index)? FolderIcon()
    {
        const int folder = 3;
        var info = new StockIconInfo { Size = sizeof(StockIconInfo) };
        return Native.SHGetStockIconInfo(folder, 0, ref info) >= 0 ? (new string(info.Path), info.Index) : null;
    }
}
