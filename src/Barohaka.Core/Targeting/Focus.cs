using System.Numerics;

namespace Barohaka.Core.Targeting;

/// <summary>
/// Which target the aim looks after when nothing is locked, and which it suggests to the player: rules kept apart from the
/// game so they are tested.
/// </summary>
public static class Focus
{
    /// <summary>A handheld weapon's focus stays unless the nearest other target is this many times nearer the cursor.</summary>
    public const float Margin = 1.25f;

    /// <summary>And by this many pixels at least (1080p reference), so two close targets do not trade the focus every tick.</summary>
    public const float MarginPixels = 8f;

    /// <summary>
    /// True when the target in focus stays: it is still there, <paramref name="previous"/> pixels from the cursor, and the
    /// nearest other is not clearly nearer (<paramref name="nearest"/>).
    /// </summary>
    public static bool Keeps(float previous, float nearest) =>
        float.IsFinite(previous) && previous <= nearest * Margin + MarginPixels;

    /// <summary>
    /// The best target by its score (lower better, never negative: 1080p-reference pixels from the cursor for a held
    /// weapon; the capture's score, 0 to 1, at a turret) among <paramref name="candidates"/>, or -1 when there is none.
    /// The <paramref name="current"/> one stays while it is there and no other is clearly better: better than
    /// <see cref="Margin"/> times it plus <paramref name="margin"/> (<see cref="MarginPixels"/> for pixels, 0 for scores),
    /// so two targets side by side do not trade the focus as the cursor moves between them. A score that is not a number
    /// is never taken.
    /// </summary>
    public static int Cursor(ReadOnlySpan<(int Id, float Score)> candidates, int current, float margin)
    {
        int best = -1;
        float bestScore = float.PositiveInfinity, currentScore = float.NaN;
        foreach (var (id, score) in candidates)
        {
            if (id == current)
            {
                currentScore = score;
            }
            else if (score < bestScore)
            {
                best = id;
                bestScore = score;
            }
        }
        return float.IsFinite(currentScore) && currentScore <= bestScore * Margin + margin ? current : best;
    }

    /// <summary>How fast a hand turns a held weapon onto a target, rad/s (a flick of the mouse).</summary>
    public const float HandTurnRate = 4f;

    /// <summary>How much of the time until a target reaches what it threatens weighs against the time to a shot.</summary>
    public const float ContactWeight = 0.5f;

    /// <summary>The slowest a target is taken to close in, m/s: one holding off still comes in time.</summary>
    public const float Drift = 2f;

    /// <summary>What a wall, door or body in the line of fire adds, seconds (a shot there must wait for an opening).</summary>
    public const float BlockedCost = 3f;

    /// <summary>The suggestion moves only to a target this much cheaper (ratio), so it does not flicker between two alike.</summary>
    public const float Hold = 0.8f;

    /// <summary>A target the player let go costs this many times more, for <see cref="ReleasedSeconds"/>.</summary>
    public const float ReleasedFactor = 2f;

    /// <summary>How long a target the player let go is passed over, seconds.</summary>
    public const double ReleasedSeconds = 3.0;

    /// <summary>
    /// What a creature the authority has <paramref name="decided"/> on is after: the player or their submarine only while
    /// it is <paramref name="attacking"/> them (a hurt one flees still targeting its attacker); else something else.
    /// </summary>
    public static Pursuit PursuitOf(bool decided, bool targetsUs, bool attacking) =>
        !decided ? Pursuit.Unknown : targetsUs && attacking ? Pursuit.Us : Pursuit.Elsewhere;

    /// <summary>
    /// How fast a target counts as closing in, m/s, given what the authority says it is after: one after the player or
    /// their submarine closes at its full <paramref name="speed"/> even while it circles; one after something else only
    /// drifts (<see cref="Drift"/> in <see cref="Cost"/>); a person, or one not decided yet, as it moves (<paramref name="measured"/>).
    /// </summary>
    public static float Closing(float measured, float speed, Pursuit pursuit) => pursuit switch
    {
        Pursuit.Us => MathF.Max(measured, speed),
        Pursuit.Elsewhere => 0f,
        _ => measured,
    };

    /// <summary>
    /// What a target costs to deal with, seconds, lower first: the time to a shot (turning the weapon onto it at
    /// <paramref name="turnRate"/>, then the round's flight), plus <see cref="ContactWeight"/> of the time it takes to reach
    /// what it threatens (the own submarine at a turret, the player with a held weapon) at the speed it closes in (at least
    /// <see cref="Drift"/>), plus <see cref="BlockedCost"/> with the line of fire blocked; halved toward no vitality left (one
    /// about to go down is a threat soon gone) and halved again for an intruder in the own submarine. Infinite when no shot
    /// reaches it.
    /// </summary>
    public static float Cost(in Prospect target, float turnRate)
    {
        if (!target.Reachable)
        {
            return float.PositiveInfinity;
        }
        float shot = MathF.Abs(target.Turn) / MathF.Max(turnRate, 0.1f) + MathF.Max(target.FlightTime, 0f);
        float contact = MathF.Max(target.Distance, 0f) / MathF.Max(target.Closing, Drift);
        float cost = shot + ContactWeight * contact + (target.Blocked ? BlockedCost : 0f);
        cost *= 0.5f + 0.5f * Math.Clamp(target.Vitality, 0f, 1f);
        return target.Intruder ? cost * 0.5f : cost;
    }

    /// <summary>
    /// The target to suggest, its id, or -1 when no shot reaches any: the cheapest (<see cref="Cost"/>), the one the
    /// player let go (<paramref name="released"/>) at <see cref="ReleasedFactor"/> times its cost; the
    /// <paramref name="current"/> suggestion stays unless another costs less than <see cref="Hold"/> of it.
    /// </summary>
    public static int Suggest(ReadOnlySpan<Prospect> targets, float turnRate, int current, int released)
    {
        int best = -1;
        float bestCost = float.PositiveInfinity, currentCost = float.PositiveInfinity;
        foreach (Prospect target in targets)
        {
            float cost = Cost(target, turnRate) * (target.Id == released ? ReleasedFactor : 1f);
            if (cost < bestCost)
            {
                bestCost = cost;
                best = target.Id;
            }
            if (target.Id == current)
            {
                currentCost = cost;
            }
        }
        return float.IsFinite(currentCost) && !(bestCost < currentCost * Hold) ? current : best;
    }
}

/// <summary>
/// A target as the suggestion weighs it: whether a shot reaches it and in sight; how far the weapon must turn onto it
/// (radians) and how long the round flies (s); how far it is from what it threatens (m) and how fast it closes in (m/s,
/// positive approaching); its vitality left (0–1); whether it is inside the own submarine.
/// </summary>
public readonly record struct Prospect(int Id, bool Reachable, bool Blocked, float Turn, float FlightTime, float Distance,
    float Closing, float Vitality, bool Intruder);

/// <summary>What a creature is after, as the authority (the server, or alone the player's own game) decides it.</summary>
public enum Pursuit : byte
{
    /// <summary>Not a creature, or not decided yet: judged by how it moves.</summary>
    Unknown,

    /// <summary>The player, their submarine or someone on it.</summary>
    Us,

    /// <summary>Something else, or nothing.</summary>
    Elsewhere,
}
