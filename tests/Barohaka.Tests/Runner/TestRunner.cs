using System.Diagnostics;
using System.Reflection;

namespace Barohaka.Tests.Runner;

/// <summary>Finds every [Test] method in the assembly, runs it, and reports. A filter argument selects by substring.</summary>
public static class TestRunner
{
    public static int Run(Assembly assembly, string? filter)
    {
        var tests = assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(method => method.GetCustomAttribute<TestAttribute>() is not null)
            .Select(method => (Name: $"{method.DeclaringType!.Name}.{method.Name}", Method: method))
            .Where(test => filter is null || test.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(test => test.Name, StringComparer.Ordinal)
            .ToList();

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
        Console.WriteLine($"{tests.Count - failures}/{tests.Count} passed, {failures} failed ({clock.Elapsed.TotalSeconds:0.00} s)");
        return failures;
    }

    private static string Describe(Exception e) => e is CheckException ? e.Message : e.ToString();
}
