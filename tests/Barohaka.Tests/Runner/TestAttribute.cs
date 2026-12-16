namespace Barohaka.Tests.Runner;

/// <summary>
/// Marks a public static, parameterless method as a test. <see cref="Edition"/> names the edition it belongs to
/// (docs/adr/0015): a runner told another edition skips it and says so; unset, it runs for every edition.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TestAttribute : Attribute
{
    public string? Edition { get; init; }
}
