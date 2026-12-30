using Fex.Windows.Interop;

namespace Fex.Windows.ContextMenu;

internal static class ShellThread
{
    /// <summary>Runs shell work that shows its own dialogs on a new thread, so that it never blocks the app.</summary>
    /// <remarks>A foreground thread: the process stays alive until the work is done.</remarks>
    public static Task<T> Run<T>(string name, Func<T> work)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var initialized = Native.OleInitialize(0);
            try
            {
                completion.SetResult(work());
            }
            catch (Exception e)
            {
                completion.SetException(e);
            }
            finally
            {
                if (initialized >= 0)
                    Native.OleUninitialize();
            }
        })
        { Name = name };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }
}
