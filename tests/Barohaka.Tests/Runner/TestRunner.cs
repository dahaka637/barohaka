using System.Diagnostics;
using System.Reflection;

namespace Barohaka.Tests.Runner;

/// <summary>
/// Finds every [Test] method in the assembly, runs it, and reports. A filter argument selects by substring; with an
/// <c>edition</c>, a test of another edition is skipped and counted apart.
/// </summary>
public static class TestRunner
{
    public static int Run(Assembly assembly, string? filter, string? edition = null)
    {
        var found = assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Select(method => (Name: $"{method.DeclaringType!.Name}.{method.Name}", Method: method, Attribute: method.GetCustomAttribute<TestAttribute>()))
            .Where(test => test.Attribute is not null && (filter is null || test.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        int skipped = found.RemoveAll(test => edition is not null && test.Attribute!.Edition is { } only && !string.Equals(only, edition, StringComparison.OrdinalIgnoreCase));
        var tests = found.Select(test => (test.Name, test.Method)).OrderBy(test => test.Name, StringComparer.Ordinal).ToList();

        int failures = 0;
        var clock = Stopwatch.StartNew();
        foreach (var (name, method) in tests)
        {
            try
            {
                method.Invoke(null, null);
            }
            catch (TargetInvocationException e) when (e.InnerException is not null)
            {
                failures++;
                Console.WriteLine($"FAIL {name}: {Describe(e.InnerException)}");
            }
        }
        string other = skipped > 0 ? $", {skipped} of the other edition skipped" : "";
        Console.WriteLine($"{tests.Count - failures}/{tests.Count} passed, {failures} failed{other} ({clock.Elapsed.TotalSeconds:0.00} s)");
        return failures;
    }

    private static string Describe(Exception e) => e is CheckException ? e.Message : e.ToString();
}
