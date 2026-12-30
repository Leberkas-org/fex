namespace Fex.Core.Files;

/// <summary>Pixels as 32-bit BGRA with premultiplied alpha, top row first, without padding.</summary>
public sealed record PixelImage(int Width, int Height, byte[] Pixels);

public interface IShellImages
{
    /// <summary>The icon Windows shows for a file, folder or drive. Blocks; needs a single-threaded apartment.</summary>
    PixelImage? LoadIcon(string path, int size);

    /// <summary>A picture of the content, or null if Windows has none.</summary>
    PixelImage? LoadThumbnail(string path, int size);
}
