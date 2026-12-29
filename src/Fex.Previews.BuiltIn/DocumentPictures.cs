namespace Fex.Previews.BuiltIn;

/// <summary>The pictures of one document. Reads only files beside it, and only as much as makes sense in a preview.</summary>
internal sealed class DocumentPictures(PreviewRequest request, CancellationToken cancellationToken)
{
    internal const int MaxPictures = 20;

    internal const long MaxBytes = 32 * 1024 * 1024;

    private const int MaxFileBytes = 50 * 1024 * 1024;

    private static readonly ImagePreviewPlugin Images = new();

    private int _count;
    private long _bytes;

    /// <param name="width">In logical pixels, if the document asks for a certain size.</param>
    /// <returns>Null if it is not shown.</returns>
    public async Task<PreviewResult.Image?> Load(string address, double? width)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_count >= MaxPictures || RelativeReference.Resolve(request.Path, address) is not { } path)
            return null;
        var type = Path.GetExtension(path).ToLowerInvariant();
        if (type != ".svg" && !Images.Info.Extensions.Contains(type))
            return null;
        _count++;
        var space = Math.Max(1, (int)Math.Min(request.Width, (width ?? double.MaxValue) * request.Scaling));
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length > (type == ".svg" ? SvgPreviewPlugin.MaxBytes : MaxFileBytes))
                return null;
            var picture = type == ".svg"
                ? await SvgPreviewPlugin.Draw(
                    await ReadAll(path), space, MaxHeight(space), request.IsDark, width is null ? request.Scaling : double.MaxValue, cancellationToken)
                : await Images.CreatePreview(request with { Path = path, Width = space, Height = MaxHeight(space) }, cancellationToken)
                    as PreviewResult.Image;
            if (picture is null || (_bytes += picture.Pixels.LongLength) > MaxBytes)
                return null;

            // The page is not requested again for more space.
            return picture with { IsScalable = false };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static int MaxHeight(int width) => Math.Min(width * 4, 4000);

    private async Task<byte[]> ReadAll(string path)
    {
        await using var file = PreviewFile.Open(path);
        var content = new MemoryStream();
        await file.CopyToAsync(content, cancellationToken);
        return content.ToArray();
    }
}
