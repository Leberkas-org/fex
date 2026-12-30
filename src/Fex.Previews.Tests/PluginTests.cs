using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Text;
using Fex.Previews.BuiltIn;
using SkiaSharp;

namespace Fex.Previews.Tests;

public sealed class PluginTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("fex-test-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Write(string name, byte[] content)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    /// <summary>Every preview runs directly and through the serializing wrapper, which must make no difference.</summary>
    private static async Task<PreviewResult> Preview(IPreviewPlugin plugin, string path, int size = 400)
    {
        var request = new PreviewRequest(path, size, size, 1.5, true);
        var direct = await plugin.CreatePreview(request, CancellationToken.None);
        var wrapped = await new SerializingPlugin(plugin).CreatePreview(request, CancellationToken.None);
        Assert.Equal(direct.GetType(), wrapped.GetType());
        Assert.Equal(SerializingPlugin.Write(direct).Bytes, SerializingPlugin.Write(wrapped).Bytes);
        return wrapped;
    }

    private Task<PreviewResult> Text(byte[] content) => Preview(new TextPreviewPlugin(), Write("a.txt", content));

    private async Task<PreviewResult.Image> Image(string name, byte[] content, int size = 400) =>
        Assert.IsType<PreviewResult.Image>(await Preview(new ImagePreviewPlugin(), Write(name, content), size));

    public static TheoryData<string, bool> Encodings => new()
    {
        { "utf-8", true }, { "utf-8", false }, { "utf-16", true }, { "utf-16BE", true }, { "utf-32", true },
    };

    [Theory]
    [MemberData(nameof(Encodings))]
    public async Task Text_encodings(string name, bool mark)
    {
        const string text = "Grüße, 世界 😀\r\nline 2";
        var encoding = Encoding.GetEncoding(name);

        var result = await Text([.. mark ? encoding.GetPreamble() : [], .. encoding.GetBytes(text)]);

        Assert.Equal(new PreviewResult.Text(text), result);
    }

    [Theory]
    [InlineData("utf-16")]
    [InlineData("utf-16BE")]
    public async Task Utf16_without_a_mark(string name) =>
        Assert.Equal(new PreviewResult.Text("Plain text, größer"), await Text(Encoding.GetEncoding(name).GetBytes("Plain text, größer")));

    [Fact]
    public async Task Old_windows_encoding() => Assert.Equal(new PreviewResult.Text("f\u00FCr"), await Text([0x66, 0xFC, 0x72]));

    [Fact]
    public async Task Empty_file() => Assert.Equal(new PreviewResult.Text(""), await Text([]));

    [Theory]
    [InlineData("a")]
    [InlineData("ä")]
    [InlineData("世")]
    [InlineData("😀")]
    public async Task Long_text_is_shortened_between_characters(string character)
    {
        var text = "x" + string.Concat(Enumerable.Repeat(character, 300_000));

        var result = Assert.IsType<PreviewResult.Text>(await Text(Encoding.UTF8.GetBytes(text)));

        Assert.True(result.IsShortened);
        Assert.InRange(result.Content.Length, TextPreviewPlugin.MaxCharacters - 1, TextPreviewPlugin.MaxCharacters);
        Assert.StartsWith(result.Content, text, StringComparison.Ordinal);
        Assert.False(char.IsHighSurrogate(result.Content[^1]));
    }

    [Fact]
    public async Task Binary_data_is_not_text()
    {
        Assert.IsType<PreviewResult.Failed>(await Text([1, 2, 0, 0, 5, 0, 0, 0, 77, 200]));
        Assert.IsType<PreviewResult.Failed>(await Text([.. Enumerable.Range(1, 200).Select(i => (byte)i)]));
    }

    private static byte[] Encode(int width, int height, SKEncodedImageFormat format)
    {
        // Red left half, blue right half.
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Blue);
        bitmap.Erase(SKColors.Red, new SKRectI(0, 0, width / 2, height));
        using var data = bitmap.Encode(format, 95);
        return data.ToArray();
    }

    private static string ColorAt(PreviewResult.Image image, int x, int y)
    {
        var p = image.Pixels.AsSpan(y * image.Stride + x * 4, 4);
        return p[2] > 180 && p[0] < 80 ? "red" : p[0] > 180 && p[2] < 80 ? "blue" : $"{p[2]},{p[1]},{p[0]},{p[3]}";
    }

    private static byte[] Bmp()
    {
        // 2 x 1 pixels, 24 bits: red, blue.
        var data = new byte[62];
        data[0] = (byte)'B';
        data[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(2), 62);
        data[10] = 54;
        data[14] = 40;
        data[18] = 2;
        data[22] = 1;
        data[26] = 1;
        data[28] = 24;
        data[56] = 255;
        data[57] = 255;
        return data;
    }

    private static byte[] Ico(params int[] sizes)
    {
        var images = sizes.Select(s => Encode(s, s, SKEncodedImageFormat.Png)).ToList();
        var data = new List<byte> { 0, 0, 1, 0, (byte)sizes.Length, 0 };
        var offset = 6 + 16 * sizes.Length;
        for (var i = 0; i < sizes.Length; i++)
        {
            data.AddRange([(byte)sizes[i], (byte)sizes[i], 0, 0, 1, 0, 32, 0]);
            data.AddRange(BitConverter.GetBytes(images[i].Length));
            data.AddRange(BitConverter.GetBytes(offset));
            offset += images[i].Length;
        }

        return [.. data, .. images.SelectMany(i => i)];
    }

    // 2 x 1 pixels: red, blue.
    private static readonly byte[] Gif =
        [.. "GIF89a"u8, 2, 0, 1, 0, 0x80, 0, 0, 255, 0, 0, 0, 0, 255, 0x2C, 0, 0, 0, 0, 2, 0, 1, 0, 0, 2, 2, 0x44, 0x0A, 0, 0x3B];

    [Fact]
    public async Task Every_format()
    {
        (string Name, byte[] Content, int Width, int Height)[] samples =
        [
            ("a.png", Encode(40, 20, SKEncodedImageFormat.Png), 40, 20),
            ("a.jpg", Encode(40, 20, SKEncodedImageFormat.Jpeg), 40, 20),
            ("a.webp", Encode(40, 20, SKEncodedImageFormat.Webp), 40, 20),
            ("a.bmp", Bmp(), 2, 1),
            ("a.gif", Gif, 2, 1),
            ("a.ico", Ico(16, 48, 32), 48, 48),
        ];
        foreach (var (name, content, width, height) in samples)
        {
            var image = await Image(name, content);
            Assert.Equal((name, width, height), (name, image.Width, image.Height));
            Assert.Equal((name, width, height), (name, image.OriginalWidth, image.OriginalHeight));
            Assert.Equal((name, "red"), (name, ColorAt(image, 0, 0)));
            Assert.Equal((name, "blue"), (name, ColorAt(image, width - 1, height - 1)));
        }
    }

    [Theory]
    [InlineData(1, 40, 20, "red", "blue", "red")]
    [InlineData(2, 40, 20, "blue", "red", "blue")]
    [InlineData(3, 40, 20, "blue", "red", "blue")]
    [InlineData(4, 40, 20, "red", "blue", "red")]
    [InlineData(5, 20, 40, "red", "red", "blue")]
    [InlineData(6, 20, 40, "red", "red", "blue")]
    [InlineData(7, 20, 40, "blue", "blue", "red")]
    [InlineData(8, 20, 40, "blue", "blue", "red")]
    public async Task Rotated_photos_are_upright(byte orientation, int width, int height, string topLeft, string topRight, string bottomLeft)
    {
        // An Exif block with only the orientation, right after the start of the file.
        byte[] tiff = [.. "II"u8, 42, 0, 8, 0, 0, 0, 1, 0, 0x12, 1, 3, 0, 1, 0, 0, 0, orientation, 0, 0, 0, 0, 0, 0, 0];
        byte[] exif = [.. "Exif"u8, 0, 0, .. tiff];
        var jpeg = Encode(40, 20, SKEncodedImageFormat.Jpeg);

        var image = await Image("a.jpg", [.. jpeg[..2], 0xFF, 0xE1, 0, (byte)(exif.Length + 2), .. exif, .. jpeg[2..]]);

        Assert.Equal((width, height), (image.Width, image.Height));
        Assert.Equal(
            (topLeft, topRight, bottomLeft),
            (ColorAt(image, 2, 2), ColorAt(image, width - 3, 2), ColorAt(image, 2, height - 3)));
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public async Task Large_images_are_scaled_down(SKEncodedImageFormat format)
    {
        var image = await Image("a." + format, Encode(9000, 3000, format), 300);

        Assert.Equal((300, 100, 9000, 3000), (image.Width, image.Height, image.OriginalWidth, image.OriginalHeight));
        Assert.Equal(("red", "blue"), (ColorAt(image, 100, 50), ColorAt(image, 200, 50)));
    }

    [Fact]
    public async Task Damaged_images()
    {
        var plugin = new ImagePreviewPlugin();
        Assert.IsType<PreviewResult.Failed>(await Preview(plugin, Write("a.png", Encoding.UTF8.GetBytes("not an image"))));
        Assert.IsType<PreviewResult.Failed>(await Preview(plugin, Write("b.png", [])));
        Assert.IsType<PreviewResult.Failed>(await Preview(plugin, Write("c.png", Encode(40, 20, SKEncodedImageFormat.Png)[..12])));
    }

    [Fact]
    public async Task Example_from_the_documentation()
    {
        var table = Assert.IsType<PreviewResult.Table>(
            await Preview(new CsvPreviewPlugin(), Write("a.csv", "name,size\na,1\nb\n"u8.ToArray())));
        Assert.Equal(["name", "size"], table.Columns);
        Assert.Equal(["a,1", "b,"], table.Rows.Select(r => string.Join(',', r)));
        Assert.IsType<PreviewResult.NotSupported>(await Preview(new CsvPreviewPlugin(), Write("b.csv", "text"u8.ToArray())));

        // The document shows exactly the code that is compiled here.
        static string Normalize(string s) => s.Replace("\r\n", "\n").Trim();
        Assert.Contains(
            Normalize(File.ReadAllText(Path.Combine(TestFolder(), "CsvPreviewPlugin.cs"))),
            Normalize(File.ReadAllText(Path.Combine(TestFolder(), "..", "..", "docs", "preview-plugins.md"))));
    }

    private static string TestFolder([CallerFilePath] string thisFile = "") => Path.GetDirectoryName(thisFile)!;
}
