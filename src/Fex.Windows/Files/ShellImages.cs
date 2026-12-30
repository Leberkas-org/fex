using System.Runtime.InteropServices;
using Fex.Core.Files;
using Fex.Windows.Interop;

namespace Fex.Windows.Files;

public sealed class ShellImages : IShellImages
{
    private const uint BiggerSizeOk = 0x1, IconOnly = 0x4, ThumbnailOnly = 0x8;

    public PixelImage? LoadIcon(string path, int size) => Load(path, size, IconOnly);

    public PixelImage? LoadThumbnail(string path, int size) => Load(path, size, ThumbnailOnly | BiggerSizeOk);

    private static PixelImage? Load(string path, int size, uint flags)
    {
        nint bitmap = 0;
        try
        {
            var factory = (IShellItemImageFactory)Native.Item(path);
            return factory.GetImage((long)size << 32 | (uint)size, flags, out bitmap) == 0 ? Read(bitmap) : null;
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or ArgumentException or InvalidCastException)
        {
            return null;
        }
        finally
        {
            if (bitmap != 0)
                _ = Native.DeleteObject(bitmap);
        }
    }

    private static unsafe PixelImage? Read(nint bitmap)
    {
        GdiBitmap info;
        if (Native.GetObjectW(bitmap, sizeof(GdiBitmap), &info) == 0)
            return null;

        var (width, height) = (info.Width, Math.Abs(info.Height));
        var pixels = new byte[width * height * 4];

        // The negative height asks for the top row first, whichever way the bitmap is stored.
        var header = new BitmapHeader { Size = sizeof(BitmapHeader), Width = width, Height = -height, Planes = 1, BitCount = 32 };
        var dc = Native.GetDC(0);
        try
        {
            fixed (byte* target = pixels)
            {
                if (Native.GetDIBits(dc, bitmap, 0, (uint)height, target, &header, 0) == 0)
                    return null;
            }
        }
        finally
        {
            _ = Native.ReleaseDC(0, dc);
        }

        FixAlpha(pixels);
        return new PixelImage(width, height, pixels);
    }

    /// <summary>
    /// Bitmaps without an alpha channel come back fully transparent. Icons have one, but their colors are not multiplied with
    /// it, which shows in colors that are brighter than their alpha allows.
    /// </summary>
    internal static void FixAlpha(byte[] pixels)
    {
        var (hasAlpha, isMultiplied) = (false, true);
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var alpha = pixels[i + 3];
            hasAlpha |= alpha != 0;
            isMultiplied &= pixels[i] <= alpha && pixels[i + 1] <= alpha && pixels[i + 2] <= alpha;
        }

        if (hasAlpha && isMultiplied)
            return;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            if (!hasAlpha)
            {
                pixels[i + 3] = 255;
                continue;
            }

            for (var color = i; color < i + 3; color++)
                pixels[color] = (byte)((pixels[color] * pixels[i + 3] + 127) / 255);
        }
    }
}
