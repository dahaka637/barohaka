namespace Barohaka.Core.Targeting;

/// <summary>A target the aimlock could follow, as seen this tick.</summary>
/// <param name="Id">Stable identity (the game entity id).</param>
/// <param name="CursorDistance">Distance from the player's cursor to the target's aim mark or body on screen, reference pixels (1080p).</param>
/// <param name="CursorAngle">Angle between the cursor direction and the target direction seen from the weapon, radians.</param>
/// <param name="HasSolution">True when a shot can currently reach it.</param>
public readonly record struct LockCandidate(int Id, float CursorDistance, float CursorAngle, bool HasSolution);

/// <summary>What the aimlock is doing.</summary>
public enum AssistPhase : byte
{
    /// <summary>Switched off: the barrel follows the player's cursor.</summary>
    Off,

    /// <summary>On, no target near the cursor.</summary>
    Searching,

    /// <summary>On and following a target: the barrel steers onto its lead.</summary>
    Following,

    /// <summary>On, the followed target has no solution this moment: the identity is kept briefly, a turret keeping to the last lead or the arc's edge (SteeringReference.Hold).</summary>
    Waiting,
}

/// <summary>Something the player should notice; the HUD animates these.</summary>
public enum AssistEvent : byte
{
    /// <summary>Nothing happened.</summary>
    None,

    /// <summary>The player switched the mode on.</summary>
    TurnedOn,

    /// <summary>The player switched the mode off.</summary>
    TurnedOff,

    /// <summary>Took a target near the cursor.</summary>
    Captured,

    /// <summary>The cursor came clearly nearer another target: followed that one.</summary>
    Switched,

    /// <summary>The player pulled the mouse away from the target.</summary>
    Released,

    /// <summary>The target died, vanished, stopped being hostile or lost its solution.</summary>
    Lost,
}

/// <summary>
/// The aimlock's rules, independent of the game (the predecessor's magnet, without moving the player's mouse). The button
/// switches the mode on and off. While on, it follows the target nearest the cursor — within <see cref="CaptureRadius"/>
/// on screen and <see cref="CaptureAngle"/> of the cursor's direction, with a shot that reaches it — and moves to another
/// target when the cursor gets clearly nearer to it. The cursor kept <see cref="ReleaseDistance"/> away from the followed
/// target for <see cref="ReleaseHold"/> lets it go (never while the player fires), and it is not taken again until the
/// cursor has left its capture zone (and at least <see cref="RecaptureDelay"/> has passed), so the player can leave it. Without a
/// solution the barrel is left to the cursor; after <see cref="LostGrace"/> the target is dropped.
/// </summary>
public sealed class AimAssist
{
    /// <summary>Screen distance within which a target is taken, reference pixels.</summary>
    public const float CaptureRadius = 120f;

    /// <summary>Angle between the cursor's and the target's direction within which a target is taken, radians (14°).</summary>
    public const float CaptureAngle = 0.2443f;

    /// <summary>
    /// How far the cursor must be from the followed target (from its body, on screen) to let it go, reference pixels. Where
    /// the cursor is, not how far the mouse travelled: the travel was summed tick by tick from the mouse position, less the
    /// ease the aimlock gave it, and what the ease left over (the game reading the mouse a tick or a scale away from where it
    /// was set) added up into releases with the target standing still and the player not touching the mouse.
    /// </summary>
    public const float ReleaseDistance = 160f;

    /// <summary>How long the cursor must stay that far before the target is let go, seconds: a flick past it is no release.</summary>
    public const double ReleaseHold = 0.15;

    /// <summary>A target the player let go is not taken again for this long, seconds.</summary>
    public const double RecaptureDelay = 0.3;

    /// <summary>How long a followed target keeps its place without a solution, seconds.</summary>
    public const double LostGrace = 0.25;

    /// <summary>How long a target without a solution is kept while the player is firing at it, seconds.</summary>
    public const double FiringGrace = 1.0;

    /// <summary>Another target takes over only under this score…</summary>
    public const float SwitchScore = 0.45f;

    /// <summary>…and under this fraction of the followed target's score.</summary>
    public const float SwitchAdvantage = 0.6f;

    private double awaySince = double.NaN;
    private double lastSolutionAt;
    private int releasedId = -1;
    private double releasedAt = double.NegativeInfinity;

    /// <summary>Current phase.</summary>
    public AssistPhase Phase { get; private set; }

    /// <summary>The followed target, or -1.</summary>
    public int TargetId { get; private set; } = -1;

    /// <summary>True while the mode is on.</summary>
    public bool Active => Phase != AssistPhase.Off;

    /// <summary>True when the barrel should be steered onto the target's lead this tick.</summary>
    public bool Steering => Phase == AssistPhase.Following;

    /// <summary>
    /// 0 on the cursor, 1 at the edge of the capture zone (the larger of the screen and angle ratios); infinity outside it or
    /// without a solution.
    /// </summary>
    public static float Score(in LockCandidate candidate)
    {
        if (!candidate.HasSolution)
        {
            return float.PositiveInfinity;
        }
        float score = MathF.Max(candidate.CursorDistance / CaptureRadius, MathF.Abs(candidate.CursorAngle) / CaptureAngle);
        return score > 1f ? float.PositiveInfinity : score;
    }

    /// <summary>Advances one tick.</summary>
    /// <param name="toggle">The aimlock button was pressed this tick.</param>
    /// <param name="candidates">Hostile, living targets this tick.</param>
    /// <param name="now">Game time, seconds.</param>
    /// <param name="firing">The player is firing: a target that loses its solution for a moment (a recoil, a round in the
    /// way) is kept for <see cref="FiringGrace"/>; one that dies or vanishes still goes at once.</param>
    /// <param name="shown">The target the guide shows (its marker), taken first on a capture so a press takes what the player sees; -1 for none.</param>
    public AssistEvent Update(bool toggle, ReadOnlySpan<LockCandidate> candidates, double now, bool firing = false, int shown = -1)
    {
        if (releasedId >= 0 && now - releasedAt >= RecaptureDelay)
        {
            int released = IndexOf(candidates, releasedId);
            if (released < 0 || float.IsPositiveInfinity(Score(candidates[released])))
            {
                releasedId = -1; // the cursor has left it: it may be taken again
            }
        }
        if (toggle)
        {
            if (Active)
            {
                TurnOff();
                return AssistEvent.TurnedOff;
            }
            Phase = AssistPhase.Searching;
            Capture(candidates, now, shown);
            return AssistEvent.TurnedOn;
        }
        if (!Active)
        {
            return AssistEvent.None;
        }
        if (TargetId < 0)
        {
            return Capture(candidates, now, shown) ? AssistEvent.Captured : AssistEvent.None;
        }

        int index = IndexOf(candidates, TargetId);
        if (index < 0)
        {
            Drop();
            return AssistEvent.Lost;
        }
        LockCandidate current = candidates[index];
        // The player takes the cursor away and keeps it there: let go. Firing at it, never.
        float away = current.CursorDistance;
        if (firing || away < ReleaseDistance)
        {
            awaySince = double.NaN;
        }
        else if (double.IsNaN(awaySince))
        {
            awaySince = now;
        }
        else if (now - awaySince >= ReleaseHold)
        {
            releasedId = TargetId;
            releasedAt = now;
            Drop();
            return AssistEvent.Released;
        }
        if (current.HasSolution)
        {
            lastSolutionAt = now;
            Phase = AssistPhase.Following;
        }
        else if (now - lastSolutionAt > (firing ? FiringGrace : LostGrace))
        {
            Drop();
            return AssistEvent.Lost;
        }
        else
        {
            Phase = AssistPhase.Waiting;
        }

        int other = Best(candidates, TargetId, out float otherScore);
        if (other >= 0 && otherScore < SwitchScore && otherScore < Score(current) * SwitchAdvantage)
        {
            Take(candidates[other], now);
            return AssistEvent.Switched;
        }
        return AssistEvent.None;
    }

    /// <summary>Switches the mode off (left the weapon, module disabled).</summary>
    public void TurnOff()
    {
        Drop();
        Phase = AssistPhase.Off;
    }

    /// <summary>
    /// Takes the target the guide shows (<paramref name="shown"/>) when a shot reaches it within the capture zone, so a
    /// press takes what the player sees; else the best (<see cref="Best"/>).
    /// </summary>
    private bool Capture(ReadOnlySpan<LockCandidate> candidates, double now, int shown)
    {
        int seen = shown >= 0 ? IndexOf(candidates, shown) : -1;
        int best = seen >= 0 && float.IsFinite(Score(candidates[seen])) && candidates[seen].Id != releasedId ? seen : Best(candidates, -1, out _);
        if (best < 0)
        {
            return false;
        }
        Take(candidates[best], now);
        return true;
    }

    private void Take(in LockCandidate candidate, double now)
    {
        TargetId = candidate.Id;
        lastSolutionAt = now;
        awaySince = double.NaN;
        Phase = AssistPhase.Following;
    }

    private void Drop()
    {
        TargetId = -1;
        awaySince = double.NaN;
        if (Phase != AssistPhase.Off)
        {
            Phase = AssistPhase.Searching;
        }
    }

    private int Best(ReadOnlySpan<LockCandidate> candidates, int excludeId, out float bestScore)
    {
        int best = -1;
        bestScore = float.PositiveInfinity;
        for (int i = 0; i < candidates.Length; i++)
        {
            int id = candidates[i].Id;
            if (id == excludeId || id == releasedId)
            {
                continue;
            }
            float score = Score(candidates[i]);
            if (score < bestScore)
            {
                bestScore = score;
                best = i;
            }
        }
        return best;
    }

    private static int IndexOf(ReadOnlySpan<LockCandidate> candidates, int id)
    {
        for (int i = 0; i < candidates.Length; i++)
        {
            if (candidates[i].Id == id)
            {
                return i;
            }
        }
        return -1;
    }
}
