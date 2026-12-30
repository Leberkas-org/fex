using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Fex.Windows.Interop;

namespace Fex.Windows.ContextMenu;

/// <summary>
/// Runs the menu extensions of installed programs on a thread of their own, one call after the other. Some of them wait
/// for their program, which may never answer, so callers only wait for a limited time.
/// </summary>
/// <remarks>
/// The thread stays for the whole life of the app. That keeps the extensions loaded, and dialogs they open need it.
/// </remarks>
internal sealed class MenuThread
{
    private const uint RunNext = 0x8000;
    private readonly ConcurrentQueue<Action> _work = new();
    private readonly Lazy<nint> _window;
    private int _late;

    public MenuThread() => _window = new Lazy<nint>(Start);

    /// <summary>True while a call is still running that somebody has stopped waiting for.</summary>
    public bool IsStuck => Volatile.Read(ref _late) > 0;

    public Task<T> Run<T>(Func<T> work)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Enqueue(() =>
        {
            try
            {
                completion.SetResult(work());
            }
            catch (Exception e)
            {
                completion.SetException(e);
            }
        });
        _ = Native.PostMessageW(_window.Value, RunNext, 0, 0);
        return completion.Task;
    }

    /// <summary>Gives up after the limit, and immediately if the thread is already stuck.</summary>
    /// <param name="discard">Receives a result that comes too late.</param>
    public async Task<(bool InTime, T? Result)> TryRun<T>(Func<T> work, TimeSpan limit, Action<T>? discard = null)
    {
        if (IsStuck)
            return (false, default);
        var task = Run(work);
        if (await Task.WhenAny(task, Task.Delay(limit)) == task)
            return (true, await task);
        GiveUp(task, discard);
        return (false, default);
    }

    /// <summary>
    /// The same for callers that cannot continue later. Meanwhile it answers messages other threads send to the caller,
    /// because the work may do so and would otherwise wait for this thread.
    /// </summary>
    public bool TryRunBlocking(Action work, TimeSpan limit)
    {
        if (IsStuck)
            return false;

        // Not disposed, because the work may still signal it after the caller has given up.
        var done = new ManualResetEvent(false);
        var task = Run(() =>
        {
            try
            {
                work();
            }
            finally
            {
                done.Set();
            }

            return true;
        });

        const uint sentMessages = 0x40, signaled = 0, message = 1;
        var watch = Stopwatch.StartNew();
        while (limit - watch.Elapsed is { Ticks: > 0 } left)
        {
            var result = Native.MsgWaitForMultipleObjectsEx(
                1, done.SafeWaitHandle.DangerousGetHandle(), (uint)Math.Ceiling(left.TotalMilliseconds), sentMessages, 0);
            GC.KeepAlive(done);
            if (result == signaled)
                return true;
            if (result == message)
                _ = Native.PeekMessageW(out _, 0, 0, 0, sentMessages << 16);
        }

        GiveUp(task, null);
        return false;
    }

    private void GiveUp<T>(Task<T> task, Action<T>? discard)
    {
        Interlocked.Increment(ref _late);
        _ = task.ContinueWith(
            t =>
            {
                if (t.IsCompletedSuccessfully)
                    discard?.Invoke(t.Result);
                else
                    _ = t.Exception;
                Interlocked.Decrement(ref _late);
            },
            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private unsafe nint Start()
    {
        var started = new TaskCompletionSource<nint>();
        var self = GCHandle.Alloc(this);
        var thread = new Thread(() =>
        {
            _ = Native.OleInitialize(0);

            // Work arrives as messages to a window, so that it also runs while a dialog of an extension is open.
            const nint messageOnly = -3;
            var window = Native.CreateWindowExW(0, "Static", null, 0, 0, 0, 0, 0, messageOnly, 0, 0, 0);
            _ = Native.SetWindowSubclass(window, &WindowProc, 1, (nuint)GCHandle.ToIntPtr(self));
            started.SetResult(window);
            while (Native.GetMessageW(out var message, 0, 0, 0) > 0)
            {
                Native.TranslateMessage(message);
                Native.DispatchMessageW(message);
            }
        })
        { Name = "fex menus", IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return started.Task.Result;
    }

    [UnmanagedCallersOnly]
    private static nint WindowProc(nint window, uint message, nint wParam, nint lParam, nuint id, nuint data)
    {
        if (message != RunNext)
            return Native.DefSubclassProc(window, message, wParam, lParam);
        if (((MenuThread)GCHandle.FromIntPtr((nint)data).Target!)._work.TryDequeue(out var work))
            work();
        return 0;
    }
}
