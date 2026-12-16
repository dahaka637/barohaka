using System.Numerics;

namespace Barohaka.Core.Targeting;

/// <summary>
/// How a hand weapon's aim moves to a better point on a body it already holds when the way there is clear (see
/// <see cref="AimChoice.Glides"/>; docs/03-aim-model.md §10): over <see cref="Seconds"/>, along the minimum-jerk path of a
/// hand's reach (it starts and stops gently and is fastest halfway), instead of in one step. The point aimed at moves at
/// once; the aim lies short of it by what remains of each move. A move begun while another is under way adds to it, the
/// way a hand corrects a reach in flight: the aim neither jumps nor stops halfway. Time is passed in.
/// </summary>
public sealed class AimGlide
{
    /// <summary>How long a move takes, seconds: a quick, deliberate correction of the hand.</summary>
    public const float Seconds = 0.2f;

    /// <summary>Moves under way at once, at most (a new choice comes every 0.1 s, a move lasts 0.2 s).</summary>
    private const int Slots = 4;

    private readonly Vector2[] ways = new Vector2[Slots];
    private readonly double[] starts = [double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity];

    /// <summary>
    /// The point aimed at jumped by <paramref name="way"/> at <paramref name="now"/>: the aim covers it from where it is.
    /// A way that is not finite is not taken.
    /// </summary>
    public void Begin(Vector2 way, double now)
    {
        if (!float.IsFinite(way.X) || !float.IsFinite(way.Y))
        {
            return;
        }
        // A free slot, else the move nearest its end, whose remainder the new one carries on.
        int slot = 0;
        for (int i = 0; i < Slots; i++)
        {
            if (starts[i] < starts[slot])
            {
                slot = i;
            }
        }
        ways[slot] = way + ways[slot] * (1f - Share(now - starts[slot]));
        starts[slot] = now;
    }

    /// <summary>How far short of the point aimed at the aim still lies at <paramref name="now"/>.</summary>
    public Vector2 Remaining(double now)
    {
        Vector2 left = Vector2.Zero;
        for (int i = 0; i < Slots; i++)
        {
            left += ways[i] * (1f - Share(now - starts[i]));
        }
        return left;
    }

    /// <summary>Ends every move: the aim is on the point aimed at.</summary>
    public void Stop()
    {
        Array.Fill(starts, double.NegativeInfinity);
        Array.Clear(ways);
    }

    /// <summary>The share of a move covered <paramref name="elapsed"/> seconds after it began, 0 to 1.</summary>
    public static float Share(double elapsed)
    {
        if (!(elapsed > 0.0))
        {
            return 0f;
        }
        if (elapsed >= Seconds)
        {
            return 1f;
        }
        float t = (float)(elapsed / Seconds);
        return t * t * t * (10f + t * (6f * t - 15f));
    }
}
