namespace Fex.App.Startup;

/// <summary>Changes Windows for the app while it is installed, and takes that back when it is uninstalled.</summary>
internal static class SetupSteps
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
