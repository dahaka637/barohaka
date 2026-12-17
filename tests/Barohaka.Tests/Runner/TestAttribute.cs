namespace Barohaka.Tests.Runner;

/// <summary>Marks a public static, parameterless method as a test.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TestAttribute : Attribute;
