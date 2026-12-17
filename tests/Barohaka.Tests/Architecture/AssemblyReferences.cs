using System.Reflection;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Architecture;

public static class AssemblyReferences
{
    [Test]
    public static void Core_ReferencesOnlyTheBcl()
    {
        Assembly core = typeof(Barohaka.Core.Resilience.CircuitBreaker).Assembly;
        string[] allowed = ["System.Runtime", "System.Collections", "System.Text.Json", "System.Memory", "System.Linq", "System.Numerics.Vectors",
            "System.Runtime.Intrinsics", "System.Text.Encodings.Web", "netstandard", "System.Private.CoreLib", "System.Runtime.InteropServices", "System.Threading"];
        foreach (AssemblyName reference in core.GetReferencedAssemblies())
        {
            Check.True(allowed.Contains(reference.Name), $"Core must not reference {reference.Name}");
        }
    }
}
