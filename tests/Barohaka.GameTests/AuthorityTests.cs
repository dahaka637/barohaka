using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Barohaka.GameTests;

/// <summary>What the mod's authority copies from the game, checked against the game's own code.</summary>
public static class AuthorityTests
{
    [Test]
    public static void Relevance_IsStillTheGamesRule()
    {
        // Authority/Relevance copies GameServer.ClientWriteIngame's test for sending a character's position (with its
        // private helper GetShortestDistance): an enabled character, within its species' DisableDistance of the client's
        // character, its view target or a spectator's position. A game update that changes those reads fails here.
        using AssemblyDefinition server = AssemblyDefinition.ReadAssembly(Repo.Path(".gameref", "DedicatedServer.dll"));
        TypeDefinition gameServer = server.MainModule.GetType("Barotrauma.Networking.GameServer");
        MethodDefinition write = gameServer.Methods.Single(m => m.Name == "ClientWriteIngame");
        var called = new HashSet<string>(write.Body.Instructions.Where(i => i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt)
            .Select(i => ((MethodReference)i.Operand).Name));
        foreach (string member in new[] { "get_Enabled", "get_DisableDistance", "get_ViewTarget", "get_SpectatePos", "get_WorldPosition" })
        {
            Check.True(called.Contains(member), $"ClientWriteIngame no longer reads {member}");
        }
        Check.True(gameServer.Methods.Concat(gameServer.NestedTypes.SelectMany(t => t.Methods)).Any(m => m.Name.Contains("GetShortestDistance")),
            "the helper the copy follows is gone");
    }

    [Test]
    public static void TheVisorsIdentifiers_AreTheContents_OnBothSides()
    {
        string item = System.Xml.Linq.XDocument.Load(Repo.Path("content", "visor", "barohaka.xml")).Root!.Element("Item")!.Attribute("identifier")!.Value;
        string buff = System.Xml.Linq.XDocument.Load(Repo.Path("content", "visor", "afflictions.xml")).Root!.Element("Affliction")!.Attribute("identifier")!.Value;
        foreach (System.Reflection.Assembly mod in new[] { GameContext.Client, GameContext.Server })
        {
            Type rules = mod.GetType("Barohaka.Visor.EnhancedVision", throwOnError: true)!;
            Check.Equal(item, rules.GetField("VisorItem")!.GetValue(null)!.ToString(), mod.GetName().Name);
            Check.Equal(buff, rules.GetField("Affliction")!.GetValue(null)!.ToString(), mod.GetName().Name);
        }
    }
}
