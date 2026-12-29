using System.Text;

namespace Fex.Previews.BuiltIn;

/// <summary>Shows the beginning of text files, and source code with colors.</summary>
public sealed class TextPreviewPlugin : IPreviewPlugin
{
    /// <summary>More would take noticeable time to lay out, and nobody reads that much in a preview.</summary>
    internal const int MaxCharacters = 32 * 1024;

    private const int MaxBytes = MaxCharacters * 4;

    private static readonly Encoding Ansi = LoadAnsi();

    public PreviewPluginInfo Info { get; } = new("fex.text", "Text",
    [
        "", ".txt", ".text", ".log", ".md", ".markdown", ".rst", ".csv", ".tsv", ".json", ".jsonc", ".json5", ".xml", ".xsd",
        ".xsl", ".xslt", ".yaml", ".yml", ".toml", ".ini", ".cfg", ".conf", ".config", ".properties", ".env", ".editorconfig",
        ".gitignore", ".gitattributes", ".gitmodules", ".dockerignore", ".cs", ".csx", ".csproj", ".props", ".targets",
        ".sln", ".slnx", ".vb", ".fs", ".fsx", ".xaml", ".axaml", ".razor", ".cshtml", ".resx", ".c", ".h", ".cpp", ".hpp",
        ".cc", ".cxx", ".hxx", ".m", ".mm", ".java", ".kt", ".kts", ".gradle", ".groovy", ".scala", ".go", ".rs", ".swift",
        ".py", ".pyw", ".rb", ".php", ".pl", ".lua", ".r", ".jl", ".dart", ".ex", ".exs", ".erl", ".hs", ".clj", ".js", ".mjs",
        ".cjs", ".jsx", ".ts", ".tsx", ".vue", ".svelte", ".html", ".htm", ".css", ".scss", ".sass", ".less", ".sql", ".sh",
        ".bash", ".zsh", ".fish", ".ps1", ".psm1", ".psd1", ".bat", ".cmd", ".reg", ".inf", ".proto", ".graphql", ".tf",
        ".hcl", ".cmake", ".mk", ".tex", ".srt", ".vtt", ".diff", ".patch", ".nfo", ".lock",
    ]);

    internal TimeSpan ColorBudget { get; init; } = SyntaxHighlighter.Budget;

    public async Task<PreviewResult> CreatePreview(PreviewRequest request, CancellationToken cancellationToken)
    {
        var (text, isShortened) = await Read(request.Path, cancellationToken);
        if (text is null)
            return new PreviewResult.Failed("This file contains binary data and can't be previewed.");
        var spans = SyntaxHighlighter.ForFile(request.Path) is { } language
            ? await SyntaxHighlighter.Color(text, language, cancellationToken, ColorBudget)
            : null;
        return new PreviewResult.Text(text, isShortened, spans is { Count: > 0 } ? spans : null);
    }

    /// <summary>The beginning of a text file. No text if it contains binary data.</summary>
    internal static async Task<(string? Text, bool IsShortened)> Read(string path, CancellationToken cancellationToken)
    {
        byte[] bytes;
        bool isWholeFile;
        await using (var file = PreviewFile.Open(path))
        {
            var buffer = new byte[MaxBytes + 1];
            var read = await file.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
            isWholeFile = read <= MaxBytes;
            bytes = buffer[..Math.Min(read, MaxBytes)];
        }

        var text = Decode(bytes);
        if (IsBinary(text))
            return (null, false);
        if (text.Length <= MaxCharacters)
            return (text, !isWholeFile);

        // Do not cut a character that consists of two parts.
        return (text[..(char.IsHighSurrogate(text[MaxCharacters - 1]) ? MaxCharacters - 1 : MaxCharacters)], true);
    }

    private static string Decode(byte[] bytes)
    {
        ReadOnlySpan<byte> data = bytes;
        if (data.StartsWith<byte>([0xFF, 0xFE, 0, 0]))
            return Encoding.UTF32.GetString(data[4..]);
        if (data.StartsWith<byte>([0xEF, 0xBB, 0xBF]))
            return Encoding.UTF8.GetString(TrimIncomplete(data[3..]));
        if (data.StartsWith<byte>([0xFF, 0xFE]))
            return Encoding.Unicode.GetString(data[2..]);
        if (data.StartsWith<byte>([0xFE, 0xFF]))
            return Encoding.BigEndianUnicode.GetString(data[2..]);
        if (GuessUtf16(data) is { } utf16)
            return utf16.GetString(data);

        // Text in another encoding is practically never valid UTF-8 by accident.
        var trimmed = TrimIncomplete(data);
        return System.Text.Unicode.Utf8.IsValid(trimmed) ? Encoding.UTF8.GetString(trimmed) : Ansi.GetString(data);
    }

    /// <summary>In UTF-16 without a mark, western characters have a zero in every second byte.</summary>
    private static Encoding? GuessUtf16(ReadOnlySpan<byte> data)
    {
        var sample = data[..Math.Min(data.Length & ~1, 4096)];
        int even = 0, odd = 0;
        for (var i = 0; i < sample.Length; i++)
        {
            if (sample[i] == 0)
                _ = i % 2 == 0 ? even++ : odd++;
        }

        var many = sample.Length / 2 * 7 / 10;
        return many == 0 ? null
            : odd >= many && even == 0 ? Encoding.Unicode
            : even >= many && odd == 0 ? Encoding.BigEndianUnicode
            : null;
    }

    /// <summary>Removes the start of a UTF-8 character whose rest was not read.</summary>
    private static ReadOnlySpan<byte> TrimIncomplete(ReadOnlySpan<byte> data)
    {
        for (var back = 1; back <= Math.Min(3, data.Length); back++)
        {
            var b = data[^back];
            if ((b & 0xC0) == 0x80)
                continue;
            var length = b >= 0xF0 ? 4 : b >= 0xE0 ? 3 : b >= 0xC0 ? 2 : 1;
            return length > back ? data[..^back] : data;
        }

        return data;
    }

    private static bool IsBinary(string text)
    {
        var control = 0;
        foreach (var c in text)
        {
            if (c == '\0')
                return true;
            if (c < ' ' && c is not ('\t' or '\r' or '\n' or '\f' or '\x1B'))
                control++;
        }

        return control > text.Length / 50;
    }

    private static Encoding LoadAnsi()
    {
        // Number 0 is the code page Windows uses for old programs in the user's language.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(0) is { CodePage: not 65001 } ansi ? ansi : Encoding.GetEncoding(1252);
    }
}
