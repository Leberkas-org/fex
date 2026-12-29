using Fex.Previews;

/// <summary>Shows a CSV file as a table.</summary>
public sealed class CsvPreviewPlugin : IPreviewPlugin
{
    private const int MaxRows = 200;

    // Text files have priority 0, so this plugin is asked first.
    public PreviewPluginInfo Info { get; } = new("example.csv", "CSV tables", [".csv"], Priority: 10);

    public async Task<PreviewResult> CreatePreview(PreviewRequest request, CancellationToken cancellationToken)
    {
        // Others must still be able to change and delete the file.
        await using var file = new FileStream(
            request.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(file);

        // Without a header line, let the text preview handle the file.
        if (await reader.ReadLineAsync(cancellationToken) is not { } header || !header.Contains(','))
            return new PreviewResult.NotSupported();

        var columns = header.Split(',');
        var rows = new List<IReadOnlyList<string>>();
        while (rows.Count < MaxRows && await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            var cells = line.Split(',');
            rows.Add([.. columns.Select((_, i) => i < cells.Length ? cells[i] : "")]);
        }

        var hasMore = await reader.ReadLineAsync(cancellationToken) is not null;
        return new PreviewResult.Table(columns, rows, IsShortened: hasMore);
    }
}
