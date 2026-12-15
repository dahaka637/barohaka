using System.Numerics;
using System.Runtime.CompilerServices;

namespace Barohaka.Tests.Runner;

/// <summary>Assertion failed.</summary>
public sealed class CheckException(string message) : Exception(message);

/// <summary>Assertions. Each failure names the expression that failed.</summary>
public static class Check
{
    public static void True(bool condition, string? because = null, [CallerArgumentExpression(nameof(condition))] string expression = "")
    {
        if (!condition)
        {
            throw new CheckException($"expected true: {expression}{Suffix(because)}");
        }
    }

    public static void False(bool condition, string? because = null, [CallerArgumentExpression(nameof(condition))] string expression = "")
    {
        if (condition)
        {
            throw new CheckException($"expected false: {expression}{Suffix(because)}");
        }
    }

    public static void Equal<T>(T expected, T actual, string? because = null, [CallerArgumentExpression(nameof(actual))] string expression = "")
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new CheckException($"{expression}: expected {expected}, got {actual}{Suffix(because)}");
        }
    }

    public static void Near(float expected, float actual, float tolerance, string? because = null, [CallerArgumentExpression(nameof(actual))] string expression = "")
    {
        if (!(MathF.Abs(expected - actual) <= tolerance))
        {
            throw new CheckException($"{expression}: expected {expected} ± {tolerance}, got {actual}{Suffix(because)}");
        }
    }

    public static void Near(Vector2 expected, Vector2 actual, float tolerance, string? because = null, [CallerArgumentExpression(nameof(actual))] string expression = "")
    {
        if (!(Vector2.Distance(expected, actual) <= tolerance))
        {
            throw new CheckException($"{expression}: expected {expected} ± {tolerance}, got {actual} (off by {Vector2.Distance(expected, actual)}){Suffix(because)}");
        }
    }

    public static void AtMost(float limit, float actual, string? because = null, [CallerArgumentExpression(nameof(actual))] string expression = "")
    {
        if (!(actual <= limit))
        {
            throw new CheckException($"{expression}: expected ≤ {limit}, got {actual}{Suffix(because)}");
        }
    }

    public static void AtLeast(float limit, float actual, string? because = null, [CallerArgumentExpression(nameof(actual))] string expression = "")
    {
        if (!(actual >= limit))
        {
            throw new CheckException($"{expression}: expected ≥ {limit}, got {actual}{Suffix(because)}");
        }
    }

    private static string Suffix(string? because) => because is null ? "" : $" — {because}";
}
