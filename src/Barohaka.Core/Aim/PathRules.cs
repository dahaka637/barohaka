using Barohaka.Core.Relations;

namespace Barohaka.Core.Aim;

/// <summary>
/// What a shot fired now ends on: nothing in range, terrain, a submarine (hostile, the own side's or another), someone
/// alive (hostile or not: crew and neutrals alike), or a body (the dead, a severed limb), which stops the round for nothing.
/// </summary>
public enum PathEnd : byte
{
    /// <summary>Nothing within reach.</summary>
    Horizon,

    /// <summary>Terrain, or anything met once the round is harmless.</summary>
    Terrain,

    /// <summary>A submarine neither hostile nor the own side's.</summary>
    Submarine,

    /// <summary>A hostile submarine.</summary>
    HostileSubmarine,

    /// <summary>Someone alive who is not hostile.</summary>
    Character,

    /// <summary>A hostile alive.</summary>
    HostileCharacter,

    /// <summary>The dead, a severed limb.</summary>
    Body,

    /// <summary>The own side's submarine (a turret's own hull).</summary>
    OwnSubmarine,
}

/// <summary>How the barrel's shot meets the guide's submarine: not near it, passing near (a miss to correct), on the hull, in its centre band.</summary>
public enum GhostState : byte
{
    /// <summary>The shot passes nowhere near.</summary>
    None,

    /// <summary>A near miss.</summary>
    Near,

    /// <summary>On the hull.</summary>
    Hull,

    /// <summary>In the hull's centre band.</summary>
    Central,
}

/// <summary>The rules of the predicted flight drawn on the HUD and the map: what it ends on, how far it still harms, where it bursts.</summary>
public static class PathRules
{
    /// <summary>A submarine met: a hostile one is a target; the own side's always a warning, never a target.</summary>
    public static PathEnd OfSubmarine(Relation relation) => relation switch
    {
        Relation.Hostile => PathEnd.HostileSubmarine,
        Relation.Friendly => PathEnd.OwnSubmarine,
        _ => PathEnd.Submarine,
    };

    /// <summary>
    /// The guide's submarine met where it will be (its ghost): a hostile one is a target, any other just a submarine; it is
    /// the target, never the own hull, whatever side it is on.
    /// </summary>
    public static PathEnd OfGhost(Relation relation) => relation == Relation.Hostile ? PathEnd.HostileSubmarine : PathEnd.Submarine;

    /// <summary>Someone met: the dead (or a severed limb) are a body; the living by their relation.</summary>
    public static PathEnd OfCharacter(bool dead, Relation relation) =>
        dead ? PathEnd.Body : relation == Relation.Hostile ? PathEnd.HostileCharacter : PathEnd.Character;

    /// <summary>A held weapon's round does not breach a hull: the own submarine's walls are walls, not the turrets' warning.</summary>
    public static PathEnd ForHand(PathEnd end) => end == PathEnd.OwnSubmarine ? PathEnd.Submarine : end;

    /// <summary>Something met past the round's deactivation (point <paramref name="reachIndex"/>) takes no damage: no hit, whatever it is.</summary>
    public static PathEnd Settle(PathEnd end, int lastIndex, int reachIndex) =>
        end != PathEnd.Horizon && lastIndex > reachIndex ? PathEnd.Terrain : end;

    /// <summary>
    /// The last sampled point at which the round still deals damage (its deactivation), or <see cref="int.MaxValue"/> when
    /// it harms to the end of the sample: up to the horizon, or a fused round, whose path ends at its burst.
    /// </summary>
    public static int ReachIndex(ReadOnlySpan<float> times, float reachSeconds, float horizonSeconds, bool fused)
    {
        if (fused || reachSeconds >= horizonSeconds)
        {
            return int.MaxValue;
        }
        for (int i = 1; i < times.Length; i++)
        {
            if (times[i] > reachSeconds)
            {
                return i - 1;
            }
        }
        return int.MaxValue;
    }

    /// <summary>The round explodes where the shot ends: an explosive one on what it meets, a fused one at its fuse in open water.</summary>
    public static bool Bursts(PathEnd end, float blastRadius, float burstReach) =>
        end != PathEnd.Horizon ? blastRadius > 0f : burstReach > 0f;
}
