using Barohaka.Core.World;
using Barotrauma;

namespace Barohaka.World;

/// <summary>
/// The world read once per tick (design §6.5): the one place that walks the game's character and submarine lists. Lists are
/// kept and refilled, so a tick allocates nothing once warm. Positions are not copied: whoever draws reads them live, so
/// nothing trembles under a camera that moves every frame. Compiled into both sides (the server has no controlled character).
/// </summary>
internal sealed class WorldFrame
{
    private readonly List<Character> characters = [];
    private readonly List<Submarine> submarines = [];

    /// <summary>Characters not removed: alive, and the dead (bodies are marked too). A list, so a foreach allocates nothing.</summary>
    public List<Character> Characters => characters;

    /// <summary>Loaded submarines, outposts, wrecks and the rest.</summary>
    public List<Submarine> Submarines => submarines;

    /// <summary>Refills the lists from the game's.</summary>
    public void Refresh()
    {
        characters.Clear();
        foreach (Character character in Character.CharacterList)
        {
            if (!character.Removed)
            {
                characters.Add(character);
            }
        }
        submarines.Clear();
        foreach (Submarine submarine in Submarine.Loaded)
        {
            if (!submarine.Removed)
            {
                submarines.Add(submarine);
            }
        }
    }

    /// <summary>Forgets every reference (a round ended, the mod stopping).</summary>
    public void Clear()
    {
        characters.Clear();
        submarines.Clear();
    }

    /// <summary>The player's own submarine (the team's main submarine), or null.</summary>
    public static Submarine? OwnOf(Character? player) => player?.TeamID switch
    {
        CharacterTeamType.Team1 => Submarine.MainSubs[0],
        CharacterTeamType.Team2 => Submarine.MainSubs[1],
        _ => null,
    };

    /// <summary>True when <paramref name="sub"/> is <paramref name="player"/>'s own submarine or something docked to it of the team.</summary>
    public static bool IsOwn(Submarine? sub, Character? player) => sub is not null && KindOf(sub, player) == StructureKind.Own;

    /// <summary>What <paramref name="sub"/> is to <paramref name="player"/> (StructureRules).</summary>
    public static StructureKind KindOf(Submarine sub, Character? player) => StructureRules.Kind(Facts(sub, player));

    /// <summary>The game's facts about <paramref name="sub"/>, relative to <paramref name="player"/>.</summary>
    public static StructureFacts Facts(Submarine sub, Character? player)
    {
        CharacterTeamType team = player?.TeamID ?? CharacterTeamType.None;
        Submarine? main = OwnOf(player);
        bool sameTeam = sub.TeamID == team && team != CharacterTeamType.None;
        // A shuttle docked to the team's submarine sails with it: the own submarine too.
        bool players = main is not null && (sub == main || sameTeam && main.DockedTo.Contains(sub));
        return new StructureFacts(players, sameTeam, sub.TeamID != CharacterTeamType.None, TypeOf(sub.Info?.Type));
    }

    private static StructureType TypeOf(SubmarineType? type) => type switch
    {
        SubmarineType.Outpost => StructureType.Outpost,
        SubmarineType.OutpostModule => StructureType.OutpostModule,
        SubmarineType.Wreck => StructureType.Wreck,
        SubmarineType.BeaconStation => StructureType.BeaconStation,
        SubmarineType.AIControlled => StructureType.Ai,
        SubmarineType.Ruin => StructureType.Ruin,
        _ => StructureType.Player,
    };
}
