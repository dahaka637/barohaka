using System.Reflection;
using System.Reflection.Emit;
using Barohaka.Gunnery;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Barohaka.Platform.Hooks;

/// <summary>
/// The bots' gunnery inside the game's turret AI (docs/adr/0025), without replacing any of it: around
/// <c>Turret.CrewAIOperate</c> a prefix opens the scope and a finalizer always closes it; inside, every read of
/// <c>AIRange</c> asks for the range the operator engages at, and <c>IsPointingTowards</c> measures the solved shot; a
/// postfix steers and judges the shot. After <c>AIObjectiveCombat.Attack</c> puts a bot's cursor on its enemy, a postfix
/// moves it onto the solved shot. Another mod that skips these calls leaves all of this idle.
/// </summary>
internal static class GunneryHooks
{
    /// <summary>The gunnery of the runtime that runs, for the patches, which are static methods. Null while none runs.</summary>
    internal static BotGunnery? Current;

    internal static IEnumerable<(string Name, MethodBase? Target)> Targets()
    {
        yield return ("Turret.CrewAIOperate", AccessTools.Method(typeof(Turret), nameof(Turret.CrewAIOperate)));
        yield return ("Turret.IsPointingTowards(Vector2)", AccessTools.Method(typeof(Turret), "IsPointingTowards", [typeof(Vector2)]));
        yield return ("Turret.AIRange", AccessTools.PropertyGetter(typeof(Turret), nameof(Turret.AIRange)));
        yield return ("AIObjectiveCombat.Attack(float)", AccessTools.Method(typeof(AIObjectiveCombat), "Attack", [typeof(float)]));
    }

    /// <summary>
    /// Puts <paramref name="gunnery"/> into the game's turret AI. Patches that fail to go in leave the gunnery off, not the
    /// mod (the visor's buff still reaches the bots); true when it runs.
    /// </summary>
    internal static bool Start(Harmony harmony, BotGunnery gunnery, Action<string, Exception> error)
    {
        try
        {
            Current = gunnery;
            Install(harmony);
            return true;
        }
        catch (Exception e)
        {
            Current = null;
            error("gunnery", e);
            return false;
        }
    }

    /// <summary>Takes <paramref name="gunnery"/> out (its patches go with the runtime's UnpatchSelf): nothing kept.</summary>
    internal static void Stop(BotGunnery gunnery)
    {
        if (Current == gunnery)
        {
            Current = null;
        }
        gunnery.Reset();
    }

    internal static void Install(Harmony harmony)
    {
        MethodBase[] t = Targets().Select(target => target.Target ?? throw new MissingMethodException(target.Name)).ToArray();
        // The pointing check first: a patched method is never inlined, and the rebuilt CrewAIOperate is compiled when patched.
        harmony.Patch(t[1], prefix: Hook(nameof(Pointing)));
        harmony.Patch(t[0], prefix: Hook(nameof(Enter)), postfix: Hook(nameof(Leave)), transpiler: Hook(nameof(RangeTranspiler)), finalizer: Hook(nameof(Close)), ilmanipulator: null);
        harmony.Patch(t[3], postfix: Hook(nameof(Attacked)));
    }

    private static HarmonyMethod Hook(string name) => new(typeof(GunneryHooks), name);

    private static void Enter(Turret __instance, Character character) => Current?.Enter(__instance, character);

    private static void Leave(Turret __instance, Character character) => Current?.Leave(__instance, character);

    private static Exception? Close(Exception? __exception)
    {
        Current?.Close();
        return __exception;
    }

    private static void Pointing(Turret __instance, ref Vector2 targetPos) => Current?.Pointing(__instance, ref targetPos);

    private static void Attacked(AIObjectiveCombat __instance) => Current?.Attacked(__instance);

    /// <summary>The range the operator engages at, for the transpiled reads of <c>AIRange</c>.</summary>
    private static float EffectiveRange(Turret turret, Character character) => Current?.Range(turret, character) ?? turret.AIRange;

    /// <summary>
    /// Every <c>this.AIRange</c> in <c>CrewAIOperate</c> becomes <c>EffectiveRange(this, character)</c>: the turret is already
    /// on the stack, the operator (argument 2) joins it. Whatever set the turret's range (its content, another mod) stays
    /// the base.
    /// </summary>
    internal static IEnumerable<CodeInstruction> RangeTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo range = AccessTools.PropertyGetter(typeof(Turret), nameof(Turret.AIRange));
        MethodInfo effective = AccessTools.Method(typeof(GunneryHooks), nameof(EffectiveRange));
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(range))
            {
                instruction.opcode = OpCodes.Ldarg_2; // keeps its labels: a jump to the read lands on the new code
                instruction.operand = null;
                yield return instruction;
                yield return new CodeInstruction(OpCodes.Call, effective);
            }
            else
            {
                yield return instruction;
            }
        }
    }

    /// <summary>The reads of <c>AIRange</c> in the game's <c>CrewAIOperate</c> and what the transpiler leaves, for the game tests.</summary>
    internal static (int Before, int After, int Effective) RangeReadsInGame()
    {
        MethodInfo operate = AccessTools.Method(typeof(Turret), nameof(Turret.CrewAIOperate));
        MethodInfo range = AccessTools.PropertyGetter(typeof(Turret), nameof(Turret.AIRange));
        MethodInfo effective = AccessTools.Method(typeof(GunneryHooks), nameof(EffectiveRange));
        List<CodeInstruction> original = PatchProcessor.GetOriginalInstructions(operate);
        int before = original.Count(i => i.Calls(range));
        List<CodeInstruction> patched = [.. RangeTranspiler(PatchProcessor.GetOriginalInstructions(operate))];
        return (before, patched.Count(i => i.Calls(range)), patched.Count(i => i.Calls(effective)));
    }
}
