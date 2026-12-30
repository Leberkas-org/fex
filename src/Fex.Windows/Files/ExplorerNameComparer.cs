using Fex.Windows.Interop;

namespace Fex.Windows.Files;

/// <summary>Compares names the way Explorer does, so that "file2" comes before "file10".</summary>
public sealed class ExplorerNameComparer : IComparer<string>
{
    public int Compare(string? x, string? y) => Native.StrCmpLogicalW(x ?? "", y ?? "");
}
