using System.Numerics;

namespace Barohaka.Core.Targeting;

/// <summary>A target the aimlock could follow, as seen this tick.</summary>
/// <param name="Id">Stable identity (the game entity id).</param>
/// <param name="CursorDistance">
/// From the player's cursor to the target on screen, reference pixels (1080p): to its body, its marker, or anywhere on the
/// path from it to its lead mark, so aiming where the prediction says is aiming at it.
/// </param>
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

    /// <summary>The player's hand went clearly nearer another target: followed that one.</summary>
    Switched,

    /// <summary>The target stayed out of the lock's area for a moment (the cursor moved away, or the target did).</summary>
    Released,

    /// <summary>The target died, vanished, stopped being hostile or lost its solution.</summary>
    Lost,
}

/// <summary>The player's hand on the mouse, for the aimlock: how far the cursor moved lately.</summary>
internal struct LockHand
{
    private Vector2 last;
    private bool seen;
    private double at;

    /// <summary>How far the cursor moved lately, reference pixels, fading over the memory given to <see cref="Move"/>.</summary>
    public float Travel;

    /// <summary>Adds the cursor's movement since the last tick (none on the first) to <see cref="Travel"/>.</summary>
    public void Move(Vector2 cursor, double now, double memory)
    {
        Vector2 move = seen ? cursor - last : Vector2.Zero;
        (last, seen) = (cursor, true);
        Travel = Travel * (float)Math.Exp(-Math.Max(now - at, 0) / memory) + move.Length();
        at = now;
    }
}

/// <summary>Finding a target among the candidates.</summary>
internal static class LockCandidates
{
    /// <summary>Where the target <paramref name="id"/> is among <paramref name="candidates"/>, or -1.</summary>
    public static int IndexOf(ReadOnlySpan<LockCandidate> candidates, int id)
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
