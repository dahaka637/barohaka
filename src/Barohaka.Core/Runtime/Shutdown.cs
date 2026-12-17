namespace Barohaka.Core.Runtime;

/// <summary>Runs the steps of a shutdown each on its own: one that throws is reported and the next still runs.</summary>
public static class Shutdown
{
    /// <summary>Runs <paramref name="steps"/> in order; a step's exception goes to <paramref name="report"/> with its name.</summary>
    public static void Run(Action<string, Exception> report, params (string Name, Action Step)[] steps)
    {
        foreach (var (name, step) in steps)
        {
            try
            {
                step();
            }
            catch (Exception e)
            {
                report(name, e);
            }
        }
    }
}
