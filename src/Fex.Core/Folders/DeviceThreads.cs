using Fex.Core.Locations;

namespace Fex.Core.Folders;

/// <summary>
/// Runs blocking disk work on its own threads, with a limit per drive or server. A server that stops answering
/// can therefore block only its own few threads, never the thread pool or other locations.
/// </summary>
public sealed class DeviceThreads(int threadsPerDevice = 4)
{
    private sealed class Device
    {
        public int Running;
        public readonly Queue<Action> Waiting = new();
    }

    private readonly Dictionary<string, Device> _devices = new(StringComparer.OrdinalIgnoreCase);

    public Task<T> Run<T>(Location location, Func<T> work, CancellationToken cancellation = default)
    {
        // Cancelling must release the caller even while the thread itself is stuck in Windows.
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = cancellation.Register(() => completion.TrySetCanceled(cancellation));

        Enqueue(location is FolderLocation folder ? folder.Device : location.Address, () =>
        {
            try
            {
                if (!completion.Task.IsCompleted)
                    completion.TrySetResult(work());
            }
            catch (OperationCanceledException)
            {
                completion.TrySetCanceled();
            }
            catch (Exception e)
            {
                completion.TrySetException(e);
            }
            finally
            {
                registration.Dispose();
            }
        });
        return completion.Task;
    }

    private void Enqueue(string key, Action work)
    {
        lock (_devices)
        {
            if (!_devices.TryGetValue(key, out var device))
                _devices[key] = device = new Device();

            if (device.Running >= threadsPerDevice)
            {
                device.Waiting.Enqueue(work);
                return;
            }

            device.Running++;
            var thread = new Thread(() => Work(device, work)) { IsBackground = true, Name = $"fex {key}" };

            // Icon and thumbnail handlers of installed programs expect a single-threaded apartment.
            if (OperatingSystem.IsWindows())
                thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
    }

    private void Work(Device device, Action? work)
    {
        while (work is not null)
        {
            work();
            lock (_devices)
            {
                if (!device.Waiting.TryDequeue(out work))
                    device.Running--;
            }
        }
    }
}
