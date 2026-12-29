using Avalonia.Threading;

namespace Fex.App.Services;

/// <summary>
/// The last resort for errors that nobody expected. They are written to a file, and the app goes on.
/// </summary>
/// <remarks>Nothing can catch an error in foreign native code or a stack that is full. Those end the program.</remarks>
internal sealed class ErrorGuard(string folder, Action<string> show)
{
    /// <summary>An error that comes back with every frame would otherwise keep the app busy forever.</summary>
    private const int MaxErrors = 20;

    private const long MaxFileSize = 1 << 20;
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(5);

    private readonly Lock _lock = new();
    private readonly Queue<long> _recent = [];

    public string File { get; } = Path.Combine(folder, "errors.log");

    public void Start(Dispatcher dispatcher)
    {
        dispatcher.UnhandledException += (_, e) => e.Handled |= Handle(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write(e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => Write(e.Exception);
    }

    /// <summary>For errors on the UI thread. False if there are so many that the app cannot go on.</summary>
    internal bool Handle(Exception error)
    {
        Write(error);
        var now = Environment.TickCount64;
        while (_recent.TryPeek(out var first) && now - first > Period.TotalMilliseconds)
            _recent.Dequeue();
        _recent.Enqueue(now);
        if (_recent.Count > MaxErrors)
            return false;
        if (_recent.Count == 1)
            show($"Something went wrong in fex: {error.Message}\nThe details are in {File}");
        return true;
    }

    private void Write(object error)
    {
        try
        {
            lock (_lock)
            {
                Directory.CreateDirectory(folder);
                if (new FileInfo(File) is { Exists: true, Length: > MaxFileSize })
                    System.IO.File.Delete(File);
                System.IO.File.AppendAllText(File, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{error}\n\n");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // There is no better place to tell about it.
        }
    }
}
