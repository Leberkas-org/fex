using Avalonia;

namespace Fex.Spikes.Shell;

internal sealed class Checks
{
    public int Failed { get; private set; }
    public bool Skipped { get; set; }

    public void That(string name, bool passed)
    {
        Console.WriteLine($"{(passed ? "PASS" : "FAIL")} {name}");
        if (!passed) Failed++;
    }
}

/// <summary>Usage: Fex.Spikes.Shell files|menu|drop|clipboard|window. Works only in a new temporary folder.</summary>
internal static class Program
{
    public static string Root { get; private set; } = "";

    [STAThread]
    public static int Main(string[] args)
    {
        Root = Directory.CreateTempSubdirectory("fex-spike-").FullName;
        Console.WriteLine($"Folder: {Root}");
        var checks = new Checks();
        try
        {
            switch (args.FirstOrDefault())
            {
                case "files": FileOperations.Check(Root, checks); break;
                case "menu": Menus.Check(Root, checks); break;
                case "drop": Transfer.CheckDrop(Root, checks); break;
                case "clipboard": Transfer.CheckClipboard(Root, checks); break;
                case "window": return AppBuilder.Configure<SpikeApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
                default: Console.WriteLine("files|menu|drop|clipboard|window"); return 2;
            }
        }
        finally { DeleteRoot(); }
        return checks.Failed > 0 ? 1 : checks.Skipped ? 3 : 0;
    }

    // Programs started from the menu may still be writing for a moment.
    private static void DeleteRoot()
    {
        for (var attempt = 0; ; attempt++)
        {
            try { Directory.Delete(Root, recursive: true); return; }
            catch (IOException) when (attempt < 20) { Thread.Sleep(250); }
        }
    }
}
