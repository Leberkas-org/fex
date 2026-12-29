using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Platform;
using Fex.App.Services;
using Fex.App.Windows;
using Fex.Core.Locations;
using Fex.Core.Settings;

namespace Fex.App.Tests;

/// <summary>Writes pictures of the window to artifacts/pictures, for people to look at.</summary>
public sealed class PictureTests
{
    [AvaloniaTheory]
    [InlineData("details-light", FolderViewMode.Details, false)]
    [InlineData("details-dark", FolderViewMode.Details, true)]
    [InlineData("large-icons", FolderViewMode.LargeIcons, false)]
    [InlineData("tiles", FolderViewMode.Tiles, false)]
    [InlineData("list", FolderViewMode.List, true)]
    public async Task Window(string name, FolderViewMode mode, bool dark)
    {
        using var shell = new TestShell();
        foreach (var folder in new[] { "Projects", "Photos 2026", "Invoices" })
            shell.Temp.Folder(folder);
        foreach (var file in new[] { "file10.txt", "file2.txt", "Report.docx", "budget.xlsx", "setup.exe", "notes.md", "archive.zip", "page.html" })
            shell.Temp.File(file, new string('x', file.Length * 700));
        Palette.Current.Apply(new PlatformColorValues { ThemeVariant = dark ? PlatformThemeVariant.Dark : PlatformThemeVariant.Light });

        var window = await shell.Open();
        window.Tabs.Add(shell.Services.OpenTab(Location.ThisPc), activate: false);
        window.Tabs.Active!.SetMode(mode);
        window.Tabs.Active.Selection.SelectOnly(1);
        await Save(window, name);

        window.Tabs.ActivateNeighbour(1);
        window.Tabs.Active!.SetMode(FolderViewMode.Tiles);
        await Save(window, name + "-pc");
        Palette.Current.Apply(new PlatformColorValues());
    }

    [AvaloniaFact]
    public async Task Preview()
    {
        using var shell = new TestShell();
        shell.Temp.File("notes.md", "# Notes\n\nGrüße aus der Vorschau.\n\n- one\n- two\n");
        shell.Temp.File("other.txt", "x");
        shell.Services.Settings.Update(s => s with { ShowPreviewPane = true });
        var window = await shell.Open();
        window.Click("notes.md");
        await TestShell.WaitFor(() => window.Preview.Message is null && window.Preview.Shown is not null);
        await Save(window, "preview");
    }

    private static async Task Save(ExplorerWindow window, string name)
    {
        // Icons arrive in the background.
        for (var i = 0; i < 40; i++)
            await TestShell.WaitFor(() => true);
        await Task.Delay(300);
        await TestShell.WaitFor(() => true);

        var folder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "artifacts", "pictures");
        Directory.CreateDirectory(folder);
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame.Save(Path.Combine(folder, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
}
