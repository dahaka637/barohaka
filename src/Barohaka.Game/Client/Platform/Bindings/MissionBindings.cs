using Barohaka.Platform.Bindings;
using System.Collections;
using System.Reflection;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;

namespace Barohaka.Client.Platform.Bindings;

/// <summary>
/// The missions' targets and the beacon's devices, kept private or internal by the game (every one of these lists reaches
/// a multiplayer client with its mission): read through typed getters. Optional one by one: a member gone leaves its
/// kind of target unmarked.
/// </summary>
internal static class MissionBindings
{
    private static readonly Type? Mineral = AccessTools.TypeByName("Barotrauma.MineralMission");
    private static readonly Type? Nest = AccessTools.TypeByName("Barotrauma.NestMission");
    private static readonly Type? Monster = AccessTools.TypeByName("Barotrauma.MonsterMission");
    private static readonly Type? Outpost = AccessTools.TypeByName("Barotrauma.AbandonedOutpostMission");
    private static readonly Type? Eliminate = AccessTools.TypeByName("Barotrauma.EliminateTargetsMission");
    private static readonly Type? End = AccessTools.TypeByName("Barotrauma.EndMission");
    private static readonly Type? Cargo = AccessTools.TypeByName("Barotrauma.CargoMission");
    private static readonly Type? Beacon = AccessTools.TypeByName("Barotrauma.BeaconMission");
    private static readonly Type? Escort = AccessTools.TypeByName("Barotrauma.EscortMission");

    private static readonly FieldInfo? MineralResources = Field(Mineral, "spawnedResources");
    private static readonly FieldInfo? NestItems = Field(Nest, "items");
    private static readonly FieldInfo? Monsters = Field(Monster, "allMonsters");
    private static readonly FieldInfo? OutpostItems = Field(Outpost, "items");
    private static readonly FieldInfo? OutpostKill = Field(Outpost, "requireKill");
    private static readonly FieldInfo? OutpostRescue = Field(Outpost, "requireRescue");
    private static readonly FieldInfo? EliminateTargets = Field(Eliminate, "allTargets");
    private static readonly FieldInfo? EndItems = Field(End, "destructibleItems");
    private static readonly FieldInfo? CargoItems = Field(Cargo, "items");
    private static readonly FieldInfo? Terrorists = Field(Escort, "terroristCharacters");
    private static readonly FieldInfo? BeaconSonar = AccessTools.Field(typeof(Level), "beaconSonar");
    private static readonly FieldInfo? BeaconTransducers = AccessTools.Field(typeof(Level), "beaconTransducers");
    private static readonly FieldInfo? EncounterBehavior = AccessTools.Field(typeof(SubmarineEncounterMission), "sonarMarkerBehavior");
    private static readonly FieldInfo? EncounterInRange = AccessTools.Field(typeof(SubmarineEncounterMission), "inSonarRange");
    private static readonly FieldInfo? EncounterHidden = AccessTools.Field(typeof(SubmarineEncounterMission), "subCurrentlyHidden");
    private static readonly Func<object, int>? Behavior = Try(() => EncounterBehavior is null ? null : Accessors.EnumField(EncounterBehavior));
    private static readonly Func<object, bool>? InRange = Try(() => EncounterInRange is null ? null : Accessors.Field<bool>(EncounterInRange));
    private static readonly Func<object, bool>? Hidden = Try(() => EncounterHidden is null ? null : Accessors.Field<bool>(EncounterHidden));
    private static readonly int? Approximate = EncounterBehavior?.FieldType is { IsEnum: true } behavior && Enum.TryParse(behavior, "Approximate", out object? value)
        ? Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture) : null;
    private static readonly PropertyInfo? SonarMode = AccessTools.Property(AccessTools.TypeByName("Barotrauma.Items.Components.Sonar"), "CurrentMode");

    /// <summary>The members bound, for the game tests.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Target)> Targets()
    {
        yield return ("MineralMission.spawnedResources", MineralResources);
        yield return ("NestMission.items", NestItems);
        yield return ("MonsterMission.allMonsters", Monsters);
        yield return ("AbandonedOutpostMission.items", OutpostItems);
        yield return ("AbandonedOutpostMission.requireKill", OutpostKill);
        yield return ("AbandonedOutpostMission.requireRescue", OutpostRescue);
        yield return ("EliminateTargetsMission.allTargets", EliminateTargets);
        yield return ("EndMission.destructibleItems", EndItems);
        yield return ("CargoMission.items", CargoItems);
        yield return ("EscortMission.terroristCharacters", Terrorists);
        yield return ("BeaconMission", Beacon);
        yield return ("Level.beaconSonar", BeaconSonar);
        yield return ("Level.beaconTransducers", BeaconTransducers);
        yield return ("Sonar.CurrentMode", SonarMode);
        yield return ("SubmarineEncounterMission.sonarMarkerBehavior", EncounterBehavior);
        yield return ("SubmarineEncounterMission.inSonarRange", EncounterInRange);
        yield return ("SubmarineEncounterMission.subCurrentlyHidden", EncounterHidden);
        yield return ("SubmarineEncounterMission.SonarLabels", AccessTools.PropertyGetter(typeof(SubmarineEncounterMission), nameof(SubmarineEncounterMission.SonarLabels)));
    }

    /// <summary>
    /// True when an encounter marks its submarine on the sonar only roughly (where it patrols, or was last seen): out of
    /// sonar range, not hidden, its marker set to approximate. Its marks can then give way to the submarine itself.
    /// </summary>
    public static bool GuessesItsSubmarine(SubmarineEncounterMission mission) =>
        Approximate is { } approximate && Behavior?.Invoke(mission) == approximate && InRange?.Invoke(mission) == false && Hidden?.Invoke(mission) == false;

    public static bool IsBeacon(Mission mission) => Is(Beacon, mission);

    /// <summary>A mining mission's minerals, by resource kind.</summary>
    public static IEnumerable<Item> Minerals(Mission mission)
    {
        if (Is(Mineral, mission) && MineralResources?.GetValue(mission) is IDictionary resources)
        {
            foreach (object? list in resources.Values)
            {
                foreach (Item item in list as IEnumerable<Item> ?? [])
                {
                    yield return item;
                }
            }
        }
    }

    public static IEnumerable<Item> NestItemsOf(Mission mission) => Items(Nest, NestItems, mission);

    public static IEnumerable<Character> MonstersOf(Mission mission) => Characters(Monster, Monsters, mission);

    public static IEnumerable<Item> OutpostItemsOf(Mission mission) => Items(Outpost, OutpostItems, mission);

    public static IEnumerable<Character> OutpostKillsOf(Mission mission) => Characters(Outpost, OutpostKill, mission);

    public static IEnumerable<Character> HostagesOf(Mission mission) => Characters(Outpost, OutpostRescue, mission);

    public static IEnumerable<Entity> EliminateTargetsOf(Mission mission) =>
        Is(Eliminate, mission) && EliminateTargets?.GetValue(mission) is IEnumerable<Entity> list ? list : [];

    public static IEnumerable<Item> EndItemsOf(Mission mission) => Items(End, EndItems, mission);

    public static IEnumerable<Item> CargoOf(Mission mission) => Items(Cargo, CargoItems, mission);

    /// <summary>The passengers or prisoners an escort mission set to turn on the crew.</summary>
    public static IEnumerable<Character> RebelsOf(Mission mission) => Characters(Escort, Terrorists, mission);

    /// <summary>The beacon's sonar while it is not working (unpowered or not active), else null.</summary>
    public static Item? IdleBeaconSonar(Level level) =>
        BeaconSonar?.GetValue(level) is Powered sonar && !(sonar.HasPower && SonarMode?.GetValue(sonar)?.ToString() == "Active") ? sonar.Item : null;

    /// <summary>The beacon's transducers without power.</summary>
    public static IEnumerable<Item> UnpoweredTransducers(Level level)
    {
        if (BeaconTransducers?.GetValue(level) is IEnumerable transducers)
        {
            foreach (object transducer in transducers)
            {
                if (transducer is Powered { HasPower: false } unpowered)
                {
                    yield return unpowered.Item;
                }
            }
        }
    }

    private static bool Is(Type? type, Mission mission) => type is not null && type.IsInstanceOfType(mission);

    private static IEnumerable<Item> Items(Type? type, FieldInfo? field, Mission mission) =>
        Is(type, mission) && field?.GetValue(mission) is IEnumerable<Item> list ? list : [];

    private static IEnumerable<Character> Characters(Type? type, FieldInfo? field, Mission mission) =>
        Is(type, mission) && field?.GetValue(mission) is IEnumerable<Character> list ? list : [];

    private static FieldInfo? Field(Type? type, string name) => type is null ? null : AccessTools.Field(type, name);

    private static T? Try<T>(Func<T?> make) where T : class
    {
        try
        {
            return make();
        }
        catch (Exception)
        {
            return null;
        }
    }
}
