namespace Fex.Core.Programs;

/// <summary>The program for working on a whole folder: VS Code.</summary>
public interface IExternalEditor
{
    /// <summary>Path of the installed program, or null. Reads the registry and the disk.</summary>
    string? Find();

    /// <summary>Opens a folder in the program that <see cref="Find"/> returned. It keeps running when this app ends.</summary>
    /// <returns>An error message, or null.</returns>
    Task<string?> Open(string program, string folder);
}
