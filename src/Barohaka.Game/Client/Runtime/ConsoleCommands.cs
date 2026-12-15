using System.Collections;
using System.Reflection;
using Barohaka.Diagnostics;
using Barotrauma;
using HarmonyLib;

namespace Barohaka.Runtime;

/// <summary>
/// Registers the "barohaka" console command. The console is internal to the game, so the command object is built by
/// reflection and the multiplayer permission whitelist gets a postfix that lets this one local command through.
/// </summary>
internal static class ConsoleCommands
{
    public const string Name = "barohaka";

    private static object? registered;

    private static readonly Type? Console = AccessTools.TypeByName("Barotrauma.DebugConsole");
    private static readonly Type? CommandType = Console?.GetNestedType("Command", BindingFlags.Public);

    /// <summary>Every game member this class binds; the game tests check the same list.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Member, string? Postfix)> Targets()
    {
        yield return ("DebugConsole", Console, null);
        yield return ("DebugConsole.Command", CommandType, null);
        yield return ("DebugConsole.Commands", Console is null ? null : AccessTools.Property(Console, "Commands"), null);
        yield return ("DebugConsole.Command..ctor", CommandType?.GetConstructor([typeof(string), typeof(string), typeof(Action<string[]>), typeof(Func<string[][]>), typeof(bool)]), null);
        yield return ("DebugConsole.Command.OnClientExecute", CommandType is null ? null : AccessTools.Field(CommandType, "OnClientExecute"), null);
        yield return ("DebugConsole.Command.RelayToServer", CommandType is null ? null : AccessTools.Field(CommandType, "RelayToServer"), null);
        yield return ("DebugConsole.IsCommandPermitted", Console is null ? null : AccessTools.Method(Console, "IsCommandPermitted"), nameof(PermittedPostfix));
    }

    public static void Register(Harmony harmony, string help, Action<string[]> execute)
    {
        var members = Targets().ToDictionary(t => t.Name, t => t.Member ?? throw new MissingMemberException(t.Name));
        var list = (IList)((PropertyInfo)members["DebugConsole.Commands"]).GetValue(null)!;
        object command = ((ConstructorInfo)members["DebugConsole.Command..ctor"]).Invoke([Name, help, execute, null, false]);
        ((FieldInfo)members["DebugConsole.Command.OnClientExecute"]).SetValue(command, execute);
        ((FieldInfo)members["DebugConsole.Command.RelayToServer"]).SetValue(command, false);
        list.Add(command);
        registered = command;
        harmony.Patch((MethodBase)members["DebugConsole.IsCommandPermitted"], postfix: new HarmonyMethod(typeof(ConsoleCommands), nameof(PermittedPostfix)));
    }

    public static void Unregister()
    {
        if (registered is null)
        {
            return;
        }
        if (Console is not null && AccessTools.Property(Console, "Commands")?.GetValue(null) is IList list)
        {
            list.Remove(registered);
        }
        registered = null;
    }

    private static void PermittedPostfix(Identifier command, ref bool __result)
    {
        try
        {
            if (!__result && command.Value is not null && command.Value.Equals(Name, StringComparison.OrdinalIgnoreCase))
            {
                __result = true;
            }
        }
        catch (Exception e)
        {
            Log.Error("console", e);
        }
    }
}
