# Preview plugins

A plugin turns a file into data, and fex displays it. The contract is the project `Fex.Previews.Abstractions`; a plugin needs nothing else.

Version 1 only has internal plugins. They are registered in `AppServices` with `PreviewPlugins.Add(new MyPlugin())`.

## Example

```csharp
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
```

## Choosing a plugin

- A plugin lists its file extensions with the dot. An empty text stands for files without an extension.
- The plugin with the highest priority is asked first. If it returns `NotSupported`, the next one is asked.
- `Failed` ends the search and shows its message to the user.

## Rules

- Open files so that others can still change, rename and delete them: `FileShare.ReadWrite | FileShare.Delete`.
- Never change the file.
- Stop soon after a cancellation. It is requested when the user selects another file, and after 10 seconds.
- A plugin with four calls that are over time and still running is removed until fex is started again.
- Calls come from background threads and can overlap.
- Return only as much as makes sense in a preview, and set `IsShortened` if something is missing.
- Scale images to the requested size, which is given in physical pixels.

## Rules for a proxy

A later plugin can forward calls to plugins in other processes. To keep that possible:

- Requests and results contain only plain, immutable data: no streams, callbacks, controls or handles.
- `PreviewPluginInfo` does not change while a plugin is registered. To change it, remove the plugin and add it again.
- `IPreviewRegistry.Add` can be called at any time. A proxy adds one plugin per external plugin, and disposes the registration when that one disappears. Its running previews are then cancelled.
- When a call is cancelled, the proxy should return at once, even if the other process is still busy.

The tests run every built-in plugin through `SerializingPlugin`, which converts requests and results to bytes and back.
