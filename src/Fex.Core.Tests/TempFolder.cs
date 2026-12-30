using Fex.Core.Navigation;

namespace Fex.Core.Tests;

/// <summary>A new folder that is deleted after the test.</summary>
public sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("fex-test-").FullName;

    public FolderLocation Location => (FolderLocation)LocationParser.FromPath(Path);

    public string File(string name, string content = "")
    {
        var path = System.IO.Path.Combine(Path, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    public FolderLocation Folder(string name)
    {
        Directory.CreateDirectory(System.IO.Path.Combine(Path, name));
        return Location.Child(name);
    }

    public void Dispose()
    {
        for (var attempt = 0; Directory.Exists(Path); attempt++)
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException) when (attempt < 40)
            {
                // A program that was ended a moment ago still uses the folder.
                Thread.Sleep(50);
            }
        }
    }
}
