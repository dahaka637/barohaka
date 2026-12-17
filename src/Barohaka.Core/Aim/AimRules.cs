using System.Numerics;

namespace Barohaka.Core.Aim;

/// <summary>
/// The aim's rules that the 2.0.x kept in its game module (aud. §3), with its numbers: how often targets are solved and
/// their line of fire checked, when the area aim takes a group's centre, and when a blast reaches the own side.
/// </summary>
public static class AimRules
{
    /// <summary>Targets other than the focus solved per tick at most.</summary>
    public const int SolvesPerTick = 3;

    /// <summary>A target other than the focus is solved again after this long, seconds.</summary>
    public const double UnlockedSolveInterval = 0.1;

    /// <summary>The line of fire is checked again after this long: the focus's, the others', seconds.</summary>
    public const double LockedBlockInterval = 0.05, OtherBlockInterval = 0.2;

    /// <summary>The weak point is chosen again after this long, seconds.</summary>
    public const double WeakPointInterval = 0.1;

    /// <summary>
    /// Away from the weapon (the aim key or the weapon reading as gone for a few ticks, mid-burst) the lock keeps its target
    /// this long before it turns off, seconds.
    /// </summary>
    public const double PauseGrace = 0.6;

    /// <summary>The command reaches the game one tick after it is computed, seconds.</summary>
    public const float CommandDelaySeconds = 1f / 60f;

    /// <summary>The area aim gathers targets within this share of the blast's reach.</summary>
    public const float GatherShare = 0.9f;

    /// <summary>The focus must stay within this share of the blast's reach from the group's impact.</summary>
    public const float HoldShare = 0.95f;

    /// <summary>
    /// The lock's mode comes back by itself, without a press, when it can work again (a weapon it guides, smart vision on)
    /// and it was waiting (left on when it had to stop) or is set always on.
    /// </summary>
    public static bool Resumes(bool usable, bool waiting, bool alwaysOn, bool active) => usable && (waiting || alwaysOn) && !active;

    /// <summary>The focus is solved every tick; another when this tick's share is not spent and it was not solved a moment ago.</summary>
    public static bool SolveNow(bool focused, int solvedThisTick, double sinceSolved) =>
        focused || solvedThisTick < SolvesPerTick && sinceSolved >= UnlockedSolveInterval;

    /// <summary>The focus's line of fire is checked several times as often as the others'.</summary>
    public static bool CheckBlockNow(bool focused, double sinceChecked) => sinceChecked >= (focused ? LockedBlockInterval : OtherBlockInterval);

    /// <summary>
    /// Whether the area aim takes the group's centre as its lead: only a round that bursts by itself (a fused one: one set
    /// off by contact alone would pass between the bodies and meet nothing), with more than one in the group, at people or
    /// creatures (a submarine is aimed at itself), when that lead still hits, keeps the focus within the blast and does not
    /// reach the own side.
    /// </summary>
    public static bool TakeGroupCentre(int members, bool focusIsSubmarine, float burstReach, bool planHits, float focusFromImpact, float radius, bool reachesOwn) =>
        members >= 2 && !focusIsSubmarine && burstReach > 0f && planHits && focusFromImpact <= radius * HoldShare && !reachesOwn;

    /// <summary>
    /// True when a blast of <paramref name="reach"/> at <paramref name="impact"/> reaches the structure the weapon stands in
    /// (its box, when it has one) or a crew member outside (<paramref name="crewOutside"/>); same units throughout.
    /// </summary>
    public static bool BlastReachesOwn(Vector2 impact, float reach, (Vector2 Min, Vector2 Max)? own, ReadOnlySpan<Vector2> crewOutside)
    {
        if (reach <= 0f)
        {
            return false;
        }
        if (own is var (min, max) && Vector2.Distance(Vector2.Clamp(impact, min, max), impact) <= reach)
        {
            return true;
        }
        foreach (Vector2 crew in crewOutside)
        {
            if (Vector2.Distance(crew, impact) <= reach)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// A contact's corner brackets: the followed one always (the lock); the others only when hostile, with the brackets
    /// on, and not already boxed by the smart vision (<paramref name="boxedByVision"/>: it is on and boxes this one, a
    /// person or a creature it shows; a submarine it never boxes).
    /// </summary>
    public static bool ShowsBrackets(bool locked, bool hostile, bool boxedByVision, bool enabled = true) =>
        locked || enabled && hostile && !boxedByVision;
}

/// <summary>Away from the weapon, the time the lock keeps its target before it turns off (<see cref="AimRules.PauseGrace"/>).</summary>
public sealed class PauseClock
{
    private double since = double.NaN;

    /// <summary>A tick away from the weapon; true when the lock should turn off now (the grace outlasted, or the player dead).</summary>
    public bool Away(double now, bool alive)
    {
        since = double.IsNaN(since) ? now : since;
        if (!alive || now - since >= AimRules.PauseGrace)
        {
            since = double.NaN;
            return true;
        }
        return false;
    }

    /// <summary>Back at the weapon.</summary>
    public void Back() => since = double.NaN;
}
