namespace Fex.App.Startup;

/// <summary>Takes back what the app has changed in Windows.</summary>
internal static class Uninstalling
{
    /// <summary>Runs every step, whatever happens to the others. There is nobody left to tell about an error.</summary>
    public static void Run(params IEnumerable<Action> steps)
    {
        foreach (var step in steps)
        {
            try
            {
                step();
            }
            catch (Exception)
            {
                // The next step does not depend on this one.
            }
        }
    }
}
