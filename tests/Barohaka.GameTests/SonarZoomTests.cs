using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Barohaka.GameTests;

/// <summary>
/// ADR 0024's fact, against the game's own code: the sonar's zoom reaches the server only from Sonar.ClientEventWrite,
/// and neither pass the mod widens (Sonar.DrawSonar, Steering.DrawHUD, Steering.UpdateHUDComponentSpecific) writes a
/// network event, so the zoom written for a pass and put back in its finalizer is never what the game sends.
/// </summary>
public static class SonarZoomTests
{
    [Test]
    public static void TheZoom_GoesOut_OnlyFromTheSonarsEventWrite()
    {
        using AssemblyDefinition game = AssemblyDefinition.ReadAssembly(Repo.Path(".gameref", "Barotrauma.dll"));
        TypeDefinition sonar = game.MainModule.GetType("Barotrauma.Items.Components.Sonar");
        TypeDefinition steering = game.MainModule.GetType("Barotrauma.Items.Components.Steering");
        Check.True(Reads(Method(sonar, "ClientEventWrite"), "zoom"), "the event sends the zoom field");
        foreach (MethodDefinition pass in new[] { Method(sonar, "DrawSonar"), Method(steering, "DrawHUD"), Method(steering, "UpdateHUDComponentSpecific") })
        {
            // Through every method of the game it calls, a few calls deep: no event is written while the zoom is widened.
            var reached = Reached(pass, depth: 4);
            Check.False(reached.Any(m => m.Name == "ClientEventWrite"), $"{pass.DeclaringType.Name}.{pass.Name} writes no network event");
            Check.False(pass.DeclaringType == sonar && reached.Any(m => m.Name == "CreateClientEvent"), $"{pass.Name} queues no sonar event");
        }
    }

    /// <summary>The game's methods <paramref name="start"/> calls, and those they call, <paramref name="depth"/> deep.</summary>
    private static HashSet<MethodDefinition> Reached(MethodDefinition start, int depth)
    {
        var seen = new HashSet<MethodDefinition> { start };
        var frontier = new List<MethodDefinition> { start };
        for (int level = 0; level < depth; level++)
        {
            var next = new List<MethodDefinition>();
            foreach (MethodDefinition method in frontier.Where(m => m.HasBody))
            {
                foreach (Instruction i in method.Body.Instructions)
                {
                    if ((i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) && i.Operand is MethodReference called
                        && called.DeclaringType.Scope == start.Module && Resolve(called) is { } definition && seen.Add(definition))
                    {
                        next.Add(definition);
                    }
                }
            }
            frontier = next;
        }
        return seen;
    }

    private static MethodDefinition? Resolve(MethodReference method)
    {
        try
        {
            return method.Resolve();
        }
        catch (AssemblyResolutionException)
        {
            return null;
        }
    }

    private static MethodDefinition Method(TypeDefinition type, string name) =>
        type.Methods.FirstOrDefault(m => m.Name == name && m.HasBody) ?? throw new InvalidOperationException($"{type.Name}.{name} is not in the game");

    private static bool Calls(MethodDefinition method, string name) =>
        method.Body.Instructions.Any(i => (i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) && i.Operand is MethodReference m && m.Name == name);

    private static bool Reads(MethodDefinition method, string field) =>
        method.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldfld && i.Operand is FieldReference f && f.Name == field);
}
