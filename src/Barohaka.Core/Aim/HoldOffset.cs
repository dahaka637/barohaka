using System.Numerics;

namespace Barohaka.Core.Aim;

/// <summary>
/// Where a held weapon's muzzle sits from its user's aim source once the arm has settled, in the weapon's frame (along the
/// barrel, across it), sim units: what a held weapon's aim is solved from (docs/03-aim-model.md §8).
/// <para>
/// The game does not turn a held weapon about a point: it places it at the hand, a physics body pulled toward where the
/// aim puts it (<c>AnimController.DoHoldItem</c>, <c>HandIK</c>), so while the weapon turns the muzzle trails and swings
/// around that place for a few tenths of a second. Solved from the muzzle as it was each tick, the aim chased that swing:
/// up close a quarter of a metre off the line is tens of degrees, the weapon turned after it, the arm swung back, and the
/// aim never settled (recorded in play: a pistol a metre and a half from a standing target swinging 55° every half
/// second). Here the offset is learnt only from a settled arm, the mean of <see cref="Window"/> ticks in which the weapon
/// turned less than <see cref="SettledTurn"/> and the muzzle stayed within <see cref="SettledSpread"/>, and held in between:
/// the aim then depends on where the target is, not on where the arm swings.
/// </para>
/// </summary>
public sealed class HoldOffset
{
    /// <summary>Ticks of a settled arm the offset is learnt from (a tenth of a second at 60 fps).</summary>
    public const int Window = 6;

    /// <summary>Largest turn of the weapon over the window for the arm to count as settled, radians (0.6°).</summary>
    public const float SettledTurn = 0.0105f;

    /// <summary>Largest spread of the muzzle over the window for the arm to count as settled, sim units (the hand's own tremor).</summary>
    public const float SettledSpread = 0.04f;

    /// <summary>How far a settled arm moves a learnt offset toward what it reads now.</summary>
    public const float LearnRate = 0.5f;

    private readonly Vector2[] offsets = new Vector2[Window];
    private readonly float[] angles = new float[Window];
    private int count, next;
    private object? weapon;
    private int facing;

    /// <summary>The offset the aim uses: the last settled one, or along the barrel alone before the arm first settles.</summary>
    public Vector2 Value { get; private set; }

    /// <summary>The distance along the barrel the aim is solved at: the length of <see cref="Value"/> (the aim runs from the aim source through the point, never across).</summary>
    public float Length => Value.Length();

    /// <summary>True once <see cref="Value"/> was learnt from a settled arm (not just its first reading).</summary>
    public bool Learnt { get; private set; }

    /// <summary>
    /// Takes this tick's reading of <paramref name="weapon"/> held facing <paramref name="facingSide"/> (±1): its launch angle
    /// and its muzzle from the aim source in the weapon's frame. Another weapon or the other side starts over, along the
    /// barrel alone (no sideways offset) until the arm settles. Returns <see cref="Value"/>.
    /// </summary>
    public Vector2 Update(object weapon, int facingSide, float angle, Vector2 measured)
    {
        if (!float.IsFinite(angle) || !float.IsFinite(measured.X) || !float.IsFinite(measured.Y))
        {
            return Value;
        }
        if (!ReferenceEquals(weapon, this.weapon) || facingSide != facing)
        {
            this.weapon = weapon;
            facing = facingSide;
            count = next = 0;
            Value = new Vector2(measured.Length(), 0f);
            Learnt = false;
        }
        offsets[next] = measured;
        angles[next] = angle;
        next = (next + 1) % Window;
        count = Math.Min(count + 1, Window);
        if (count == Window && Settled())
        {
            Vector2 sum = Vector2.Zero;
            foreach (Vector2 offset in offsets)
            {
                sum += offset;
            }
            // The hand trembles a few centimetres even at rest: a settled arm moves the offset halfway, not all the way.
            Value = Learnt ? Vector2.Lerp(Value, sum / Window, LearnRate) : sum / Window;
            Learnt = true;
        }
        return Value;
    }

    /// <summary>Forgets the weapon (none held): the next reading starts over.</summary>
    public void Reset()
    {
        weapon = null;
        count = next = 0;
        Value = Vector2.Zero;
        Learnt = false;
    }

    private bool Settled()
    {
        float low = angles[0], high = angles[0];
        Vector2 min = offsets[0], max = offsets[0];
        for (int i = 1; i < Window; i++)
        {
            // Angles near ±π are taken relative to the first, so a weapon pointing straight back reads as still.
            float a = angles[0] + Mathematics.Angle.Delta(angles[0], angles[i]);
            low = MathF.Min(low, a);
            high = MathF.Max(high, a);
            min = Vector2.Min(min, offsets[i]);
            max = Vector2.Max(max, offsets[i]);
        }
        return high - low <= SettledTurn && Vector2.Distance(min, max) <= SettledSpread;
    }
}
