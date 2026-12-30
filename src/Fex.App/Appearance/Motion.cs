using System.Runtime.InteropServices;

namespace Fex.App.Appearance;

internal static partial class Motion
{
    private const uint ClientAreaAnimation = 0x1042;

    /// <summary>Users can turn animations off in Windows, because they distract or make them sick.</summary>
    public static bool IsWanted => !SystemParametersInfoW(ClientAreaAnimation, 0, out var isOn, 0) || isOn != 0;

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfoW(uint action, uint parameter, out int value, uint flags);
}
