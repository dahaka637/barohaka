using System.Reflection;

namespace Barohaka.Diagnostics;

/// <summary>
/// Test seam (docs/06 §3): when the environment variable <c>BAROHAKA_HARNESS</c> names an assembly, it is loaded after
/// start-up and its <c>Barohaka.Scenarios.Harness.Start(object runtime)</c> is called. Absent the variable, nothing happens.
/// Used only by tools/scenario.sh to drive scripted in-game scenarios.
/// </summary>
internal static class TestHarness
{
    public const string Variable = "BAROHAKA_HARNESS";

    public static void LoadIfRequested(object runtime)
    {
        string? path = Environment.GetEnvironmentVariable(Variable);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }
        try
        {
            Assembly harness = Assembly.LoadFrom(path);
            harness.GetType("Barohaka.Scenarios.Harness", throwOnError: true)!.GetMethod("Start", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [runtime]);
            Log.Info("harness", $"loaded {path}");
        }
        catch (Exception e)
        {
            Log.Error("harness", e);
        }
    }
}
