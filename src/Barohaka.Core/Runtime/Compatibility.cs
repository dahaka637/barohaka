namespace Barohaka.Core.Runtime;

/// <summary>The start-up check's verdict when the game changed under the mod.</summary>
public static class Compatibility
{
    /// <summary>
    /// One line naming every member that did not resolve: the log lets one warning per area through at a time, so a line
    /// per member would show only the first.
    /// </summary>
    public static string Report(IReadOnlyList<string> missing, string builtFor, string runningOn) =>
        $"built for Barotrauma {builtFor}, running on {runningOn}: {missing.Count} references do not resolve, so Barohaka stays off. Missing: {string.Join("; ", missing)}";
}
