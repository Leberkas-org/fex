namespace Fex.Previews.BuiltIn;

internal static class PreviewFile
{
    /// <summary>Opens a file for reading while others may write, rename or delete it.</summary>
    public static FileStream Open(string path) => new(
        path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.Asynchronous);
}
