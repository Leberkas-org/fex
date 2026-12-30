namespace Fex.Core.Programs;

public interface IShellLauncher
{
    /// <summary>Opens a file with its default program, or lets the user choose one if there is none.</summary>
    /// <returns>An error message, or null.</returns>
    Task<string?> Open(string path);

    /// <summary>Shows a page in the default browser.</summary>
    /// <param name="address">With http or https. Everything else is refused, because it could start a program.</param>
    /// <returns>An error message, or null.</returns>
    Task<string?> OpenWebsite(Uri address);

    /// <exception cref="TimeoutException">An installed program does not respond.</exception>
    Task ShowProperties(IReadOnlyList<string> paths, nint window);
}
