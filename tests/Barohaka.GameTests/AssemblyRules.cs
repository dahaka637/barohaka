using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;

namespace Barohaka.GameTests;

/// <summary>The design's rules (§7) that only the built assemblies show.</summary>
public static class AssemblyRules
{
    /// <summary>Static fields that may change after start, each with the reason. Empty is the goal.</summary>
    private static readonly Dictionary<string, string> MutableStatics = new(StringComparer.Ordinal)
    {
        ["Barohaka.Client.Platform.ClientRuntime::Current"] = "the one way into the runtime for the Harmony patches, which are static methods",
        ["Barohaka.Platform.Hooks.GunneryHooks::Current"] = "the one way into the bots' gunnery for its Harmony patches, which are static methods",
    };

    [Test]
    public static void Assemblies_NoMutableStatics()
    {
        var found = new List<string>();
        foreach (string side in new[] { "Client", "Server" })
        {
            using var stream = File.OpenRead(Repo.Path("build", side, $"Barohaka.{side}.dll"));
            using var pe = new PEReader(stream);
            MetadataReader metadata = pe.GetMetadataReader();
            foreach (TypeDefinitionHandle typeHandle in metadata.TypeDefinitions)
            {
                TypeDefinition type = metadata.GetTypeDefinition(typeHandle);
                string typeName = metadata.GetString(type.Name);
                // Compiler-made types (closure caches, fixed data) are not the mod's state.
                if (typeName.StartsWith('<'))
                {
                    continue;
                }
                foreach (FieldDefinitionHandle fieldHandle in type.GetFields())
                {
                    FieldDefinition field = metadata.GetFieldDefinition(fieldHandle);
                    FieldAttributes attributes = field.Attributes;
                    if ((attributes & FieldAttributes.Static) == 0 || (attributes & (FieldAttributes.InitOnly | FieldAttributes.Literal)) != 0)
                    {
                        continue;
                    }
                    string name = $"{metadata.GetString(type.Namespace)}.{typeName}::{metadata.GetString(field.Name)}";
                    if (!MutableStatics.ContainsKey(name))
                    {
                        found.Add(name);
                    }
                }
            }
        }
        Check.True(found.Count == 0, "mutable static fields: " + string.Join(", ", found));
    }

    [Test]
    public static void EachAssembly_HasOnePlugin()
    {
        foreach (Assembly assembly in new[] { GameContext.Client, GameContext.Server })
        {
            bool client = assembly.GetName().Name == "Barohaka.Client";
            Type plugin = (client ? GameContext.Instance : GameContext.ServerSide).Load(client ? "Barotrauma.dll" : "DedicatedServer.dll")
                .GetType("Barotrauma.Plugins.IBarotraumaPlugin", throwOnError: true)!;
            int count = assembly.GetTypes().Count(t => !t.IsAbstract && plugin.IsAssignableFrom(t));
            Check.Equal(1, count, assembly.GetName().Name);
        }
    }
}
