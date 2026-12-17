using System.Reflection;
using System.Runtime.CompilerServices;
using Barohaka.Tests.Runner;

namespace Barohaka.GameTests;

/// <summary>
/// The bots' gunnery against the game's own types, on the client's build and the dedicated server's: without the visor's
/// buff a bot's turret AI is the game's (the range it engages at, the point its pointing check measures, its cursor).
/// </summary>
public static class GunneryTests
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    [Test]
    public static void WithoutTheVisor_ABotsTurretAIIsTheGames()
    {
        foreach (var (context, mod, game) in new[] { (GameContext.Instance, GameContext.Client, "Barotrauma.dll"), (GameContext.ServerSide, GameContext.Server, "DedicatedServer.dll") })
        {
            string side = mod.GetName().Name!;
            Assembly barotrauma = context.Load(game);
            Type turretType = barotrauma.GetType("Barotrauma.Items.Components.Turret", throwOnError: true)!;
            Type characterType = barotrauma.GetType("Barotrauma.Character", throwOnError: true)!;
            Type vector = context.Load("XNATypes.dll").GetType("Microsoft.Xna.Framework.Vector2", throwOnError: true)!;
            // A turret whose content gives 35 m; a character the AI could run (no player's), without the buff.
            object turret = RuntimeHelpers.GetUninitializedObject(turretType);
            turretType.GetProperty("AIRange")!.SetValue(turret, 3500f);
            object bot = RuntimeHelpers.GetUninitializedObject(characterType);

            Type hooks = mod.GetType("Barohaka.Platform.Hooks.GunneryHooks", throwOnError: true)!;
            FieldInfo current = hooks.GetField("Current", Any)!;
            MethodInfo effectiveRange = hooks.GetMethod("EffectiveRange", Any)!;
            Check.Equal(3500f, (float)effectiveRange.Invoke(null, [turret, bot])!, $"{side}: no gunnery running, the turret's own range");

            object gunnery = NewGunnery(mod);
            current.SetValue(null, gunnery);
            try
            {
                Type gunneryType = gunnery.GetType();
                gunneryType.GetMethod("Enter", Any)!.Invoke(gunnery, [turret, bot]);
                Check.Equal(3500f, (float)effectiveRange.Invoke(null, [turret, bot])!, $"{side}: a bot without the visor engages at the turret's own range");

                object point = Activator.CreateInstance(vector, 1234f, -567f)!;
                object?[] pointing = [turret, point];
                gunneryType.GetMethod("Pointing", Any)!.Invoke(gunnery, pointing);
                Check.Equal(point, pointing[1], $"{side}: the game's pointing check measures its own point");

                object cursor = characterType.GetProperty("CursorPosition")!.GetValue(bot)!;
                gunneryType.GetMethod("Leave", Any)!.Invoke(gunnery, [turret, bot]);
                gunneryType.GetMethod("Close", Any)!.Invoke(gunnery, null);
                Check.Equal(cursor, characterType.GetProperty("CursorPosition")!.GetValue(bot), $"{side}: the bot's cursor stays the game's");
                Check.False((bool)gunneryType.GetMethod("Buffed", Any)!.Invoke(null, [bot])!, $"{side}: no buff, no bot gunnery");
            }
            finally
            {
                current.SetValue(null, null);
            }
        }
    }

    /// <summary>The gunnery as the runtimes make it: the world frame, a journal in a scratch folder, a log that fails the test.</summary>
    private static object NewGunnery(Assembly mod)
    {
        object frame = Activator.CreateInstance(mod.GetType("Barohaka.World.WorldFrame", throwOnError: true)!, nonPublic: true)!;
        string folder = Path.Combine(Path.GetTempPath(), "barohaka-gametests-gunnery");
        object journal = Activator.CreateInstance(mod.GetType("Barohaka.Core.Diagnostics.Journal", throwOnError: true)!,
            [folder, (Func<double>)(() => 0.0), 2_000_000L, 3])!;
        Action<string, Exception> error = (area, e) => throw new InvalidOperationException($"the gunnery failed in {area}", e);
        return Activator.CreateInstance(mod.GetType("Barohaka.Gunnery.BotGunnery", throwOnError: true)!, Any, null, [frame, journal, error], null)!;
    }
}
