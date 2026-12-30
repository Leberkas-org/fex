using System.Runtime.InteropServices;
using Avalonia;

namespace Fex.App.Windows;

internal static partial class PointerPosition
{
    public static PixelPoint Get()
    {
        _ = GetCursorPos(out var point);
        return new PixelPoint((int)point, (int)(point >> 32));
    }

    [LibraryImport("user32")]
    private static partial int GetCursorPos(out long point);
}
