using System.IO.Pipes;
using System.Runtime.InteropServices;
using Avalonia;

namespace Fex.App.Services;

/// <summary>
/// Lets the app run once per user session. Later starts pass their arguments to the first one and end.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly string _name;
    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _stop = new();

    private SingleInstance(string name, Mutex mutex)
    {
        _name = name;
        _mutex = mutex;
    }

    /// <summary>Returns null if another instance has taken over the arguments.</summary>
    /// <param name="name">Must be the same for all instances.</param>
    public static SingleInstance? Start(string name, IReadOnlyList<string> arguments)
    {
        // Pipes are visible to all sessions of the computer, mutexes named "Local\" only to this one.
        name += $"-{System.Diagnostics.Process.GetCurrentProcess().SessionId}";
        while (true)
        {
            var mutex = new Mutex(false, $@"Local\{name}", out var isFirst);
            if (isFirst)
                return new SingleInstance(name, mutex);
            mutex.Dispose();
            if (Send(name, arguments))
                return null;

            // The other instance was just ending. Take its place.
        }
    }

    private static bool Send(string name, IReadOnlyList<string> arguments)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            pipe.Connect(2000);

            // Without this, Windows would only let the new window blink in the taskbar.
            if (PointerPosition.GetNamedPipeServerProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out var process) != 0)
                _ = PointerPosition.AllowSetForegroundWindow(process);

            using var writer = new BinaryWriter(pipe);
            writer.Write(arguments.Count);
            foreach (var argument in arguments)
                writer.Write(argument);
            writer.Flush();
            return pipe.ReadByte() == 1;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <param name="opened">Called on a background thread with the arguments of a later start.</param>
    public void Listen(Action<IReadOnlyList<string>> opened) => _ = Task.Run(async () =>
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(
                    _name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(_stop.Token);

                using var reader = new BinaryReader(pipe);
                var arguments = new string[Math.Clamp(reader.ReadInt32(), 0, 100)];
                for (var i = 0; i < arguments.Length; i++)
                    arguments[i] = reader.ReadString();
                opened(arguments);
                pipe.WriteByte(1);
                await pipe.FlushAsync(_stop.Token);
            }
            catch (IOException)
            {
                // The other side went away. Wait for the next one.
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    });

    public void Dispose()
    {
        _stop.Cancel();
        _mutex.Dispose();
    }
}

internal static partial class PointerPosition
{
    public static PixelPoint Get()
    {
        _ = GetCursorPos(out var point);
        return new PixelPoint((int)point, (int)(point >> 32));
    }

    [LibraryImport("user32")]
    private static partial int GetCursorPos(out long point);

    [LibraryImport("user32")]
    internal static partial int AllowSetForegroundWindow(uint process);

    [LibraryImport("kernel32")]
    internal static partial int GetNamedPipeServerProcessId(nint pipe, out uint process);
}
