using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Barohaka.Compatibility;

/// <summary>
/// Resolves every type and member this assembly references in other assemblies, as the runtime would on first use.
/// A game update that renamed or re-signed something Barohaka calls is reported by name at load, before any hook is
/// installed, instead of surfacing later as a <see cref="MissingMethodException"/> in the middle of a round.
/// </summary>
internal static class LinkCheck
{
    /// <summary>Assemblies whose members are checked; the BCL is assumed present.</summary>
    private static readonly string[] Checked = ["Barotrauma", "DedicatedServer", "BarotraumaCore", "XNATypes", "Farseer.NetStandard", "Lidgren.NetStandard", "0Harmony"];

    /// <summary>The game's MonoGame goes by its platform (MonoGame.Framework.Linux.NetStandard, .Windows.NetStandard).</summary>
    private const string MonoGame = "MonoGame.Framework.";

    /// <summary>
    /// Returns the unresolved references ("Type::Member: reason"); empty means compatible. Members of generic
    /// instantiations and vararg signatures cannot be resolved without a generic context; they are counted in
    /// <paramref name="skipped"/> and covered by the game tests instead.
    /// </summary>
    public static List<string> Run(Assembly assembly, out int resolved, out int skipped)
    {
        var missing = new List<string>();
        resolved = 0;
        skipped = 0;
        Module module = assembly.ManifestModule;
        using var stream = File.OpenRead(assembly.Location);
        using var pe = new PEReader(stream);
        MetadataReader metadata = pe.GetMetadataReader();

        foreach (TypeReferenceHandle handle in metadata.TypeReferences)
        {
            TypeReference reference = metadata.GetTypeReference(handle);
            if (!IsChecked(metadata, reference.ResolutionScope))
            {
                continue;
            }
            try
            {
                module.ResolveType(MetadataTokens.GetToken(handle));
                resolved++;
            }
            catch (Exception e) when (e is TypeLoadException or FileNotFoundException or FileLoadException or BadImageFormatException)
            {
                missing.Add($"{metadata.GetString(reference.Namespace)}.{metadata.GetString(reference.Name)}: {e.GetType().Name}");
            }
        }

        foreach (MemberReferenceHandle handle in metadata.MemberReferences)
        {
            MemberReference reference = metadata.GetMemberReference(handle);
            if (reference.Parent.Kind != HandleKind.TypeReference)
            {
                skipped++;
                continue;
            }
            if (!IsChecked(metadata, metadata.GetTypeReference((TypeReferenceHandle)reference.Parent).ResolutionScope))
            {
                continue;
            }
            try
            {
                module.ResolveMember(MetadataTokens.GetToken(handle));
                resolved++;
            }
            catch (Exception e) when (e is MissingMemberException or TypeLoadException or FileNotFoundException or FileLoadException or BadImageFormatException)
            {
                TypeReference parent = metadata.GetTypeReference((TypeReferenceHandle)reference.Parent);
                missing.Add($"{metadata.GetString(parent.Namespace)}.{metadata.GetString(parent.Name)}::{metadata.GetString(reference.Name)}: {e.GetType().Name}");
            }
            catch (ArgumentException)
            {
                skipped++;
            }
        }
        return missing;
    }

    private static bool IsChecked(MetadataReader metadata, EntityHandle scope)
    {
        while (scope.Kind == HandleKind.TypeReference)
        {
            scope = metadata.GetTypeReference((TypeReferenceHandle)scope).ResolutionScope;
        }
        if (scope.Kind != HandleKind.AssemblyReference)
        {
            return false;
        }
        string name = metadata.GetString(metadata.GetAssemblyReference((AssemblyReferenceHandle)scope).Name);
        return Array.IndexOf(Checked, name) >= 0 || name.StartsWith(MonoGame, StringComparison.Ordinal);
    }
}
