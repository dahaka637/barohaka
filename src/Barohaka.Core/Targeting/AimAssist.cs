using System.Numerics;

namespace Barohaka.Core.Targeting;

/// <summary>
/// The aimlock's rules, independent of the game. The button switches the mode on and off. While on, the lock has one
/// area, <see cref="CaptureRadius"/> around the cursor (the player's setting), measured to the target's body or anywhere
/// on the path to its lead mark: a target with a shot that reaches it inside the area (and within a matching angle of the
/// cursor's direction) is taken, and the weapon follows it while the player's mouse is left alone. Out of the area for
/// <see cref="ReleaseHold"/> (the cursor moved or the target did) it is let go, never while the player fires, and not taken
/// again until the cursor has left it. Another target takes over when the player's hand goes clearly nearer to it: one
/// passing a resting cursor takes nothing. Without a solution the barrel is left to the cursor; after <see cref="LostGrace"/>
/// the target is dropped.
/// </summary>
public sealed class AimAssist
{
    /// <summary>The area's radius a profile starts with, reference pixels.</summary>
    public const float DefaultCaptureRadius = 120f;

    /// <summary>Angle between the cursor's and the target's direction within which a target is taken at the default radius, radians (14°); it grows with the radius.</summary>
    public const float CaptureAngle = 0.2443f;

    /// <summary>A followed target is out of the area only this many radii away: its edge does not flicker on and off.</summary>
    public const float ReleaseMargin = 1.1f;

    /// <summary>
    /// How long a followed target must stay out of the area to be let go (a flick past it is no release), and how long one
    /// let go is not taken again, seconds.
    /// </summary>
    public const double ReleaseHold = 0.15, RecaptureDelay = 0.3;

    /// <summary>How long a followed target keeps its place without a solution, seconds; while the player fires at it, the longer.</summary>
    public const double LostGrace = 0.25, FiringGrace = 1.0;

    /// <summary>
    /// Another target takes over only under this score, under this fraction of the followed target's, and with the hand
    /// moved this far lately (reference pixels, fading over <see cref="SwitchMemory"/>): a target passing a resting cursor takes nothing.
    /// </summary>
    public const float SwitchScore = 0.45f, SwitchAdvantage = 0.6f, SwitchTravel = 24f;

    /// <summary>How long the hand's movement is remembered for a switch, seconds (it fades over this).</summary>
    public const double SwitchMemory = 0.4;

    private double awaySince = double.NaN;
    private double lastSolutionAt;
    private int releasedId = -1;
    private double releasedAt = double.NegativeInfinity;
    private LockHand hand;

    /// <summary>The area's radius, reference pixels (the player's setting).</summary>
    public float CaptureRadius { get; set; } = DefaultCaptureRadius;

    /// <summary>Current phase.</summary>
    public AssistPhase Phase { get; private set; }

    /// <summary>The followed target, or -1.</summary>
    public int TargetId { get; private set; } = -1;

    /// <summary>True while the mode is on.</summary>
    public bool Active => Phase != AssistPhase.Off;

    /// <summary>True when the barrel should be steered onto the target's lead this tick.</summary>
    public bool Steering => Phase == AssistPhase.Following;

    /// <summary>
    /// 0 on the cursor, 1 at the edge of the area (the larger of the screen and angle ratios); infinity outside it or without
    /// a solution.
    /// </summary>
    public float Score(in LockCandidate candidate)
    {
        if (!candidate.HasSolution)
        {
            return float.PositiveInfinity;
        }
        float angle = CaptureAngle * CaptureRadius / DefaultCaptureRadius;
        float score = MathF.Max(candidate.CursorDistance / CaptureRadius, MathF.Abs(candidate.CursorAngle) / angle);
        return score > 1f ? float.PositiveInfinity : score;
    }

    /// <summary>Advances one tick.</summary>
    /// <param name="toggle">The aimlock button was pressed this tick.</param>
    /// <param name="candidates">Hostile, living targets this tick.</param>
    /// <param name="now">Game time, seconds.</param>
    /// <param name="firing">The player is firing: the target is not let go, and one that loses its solution for a moment (a
    /// recoil, a round in the way) is kept for <see cref="FiringGrace"/>; one that dies or vanishes still goes at once.</param>
    /// <param name="shown">The target the guide shows (its marker), taken first on a capture so a press takes what the player sees; -1 for none.</param>
    /// <param name="cursor">The mouse on screen, reference pixels: its movement is the player's hand.</param>
    public AssistEvent Update(bool toggle, ReadOnlySpan<LockCandidate> candidates, double now, bool firing = false, int shown = -1, Vector2 cursor = default)
    {
        hand.Move(cursor, now, SwitchMemory);
        if (releasedId >= 0 && now - releasedAt >= RecaptureDelay)
        {
            int released = LockCandidates.IndexOf(candidates, releasedId);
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

        int index = LockCandidates.IndexOf(candidates, TargetId);
        if (index < 0)
        {
            Drop();
            return AssistEvent.Lost;
        }
        LockCandidate current = candidates[index];
        if (firing || current.CursorDistance <= CaptureRadius * ReleaseMargin)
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

        if (hand.Travel >= SwitchTravel)
        {
            int other = Best(candidates, TargetId, out float otherScore);
            if (other >= 0 && otherScore < SwitchScore && otherScore < current.CursorDistance / CaptureRadius * SwitchAdvantage)
            {
                Take(candidates[other], now);
                return AssistEvent.Switched;
            }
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
    /// Takes the target the guide shows (<paramref name="shown"/>) when a shot reaches it within the area, so a press takes
    /// what the player sees; else the best (<see cref="Best"/>).
    /// </summary>
    private bool Capture(ReadOnlySpan<LockCandidate> candidates, double now, int shown)
    {
        int seen = shown >= 0 ? LockCandidates.IndexOf(candidates, shown) : -1;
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
        hand.Travel = 0f; // the hand must move again before another takes over: no ping-pong between two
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
}
