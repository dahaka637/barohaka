using Barohaka.Core.Aim;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class HeldAimTests
{
    private static readonly float Gain = HeldAim.Gain(1f / 60f);

    [Test]
    public static void Gain_IsTheGamesSmoothStepAtSixtyFps()
    {
        // SmoothStep(0, 1, 25/60): 3x² - 2x³.
        Check.Near(0.37616f, Gain, 1e-4f);
        Check.Near(1f, HeldAim.Gain(0.1f), 1e-6f, "a long frame turns all the way");
    }

    [Test]
    public static void Target_PutsTheItemOnTheWantedAngleInOneTick()
    {
        // Any step whose lead fits the bound (a target crossing at up to 5 rad/s) is met exactly.
        foreach (float rotation in new[] { 1.2f, 3.1f, 4.0f })
        {
            foreach (float step in new[] { -0.085f, -0.05f, 0f, 0.01f, 0.085f })
            {
                float wanted = rotation + step;
                float next = HeldAim.Next(rotation, HeldAim.Target(rotation, wanted, Gain), Gain);
                Check.Near(HeldAim.WrapTwoPi(wanted), next, 1e-4f, $"from {rotation} by {step}");
            }
        }
        // A larger jump: faster than the game's own easing, never past the wanted angle.
        foreach (float step in new[] { -0.6f, 0.3f })
        {
            float plain = HeldAim.Next(2f, 2f + step, Gain), next = HeldAim.Next(2f, HeldAim.Target(2f, 2f + step, Gain), Gain);
            Check.True(MathF.Abs(next - (2f + step)) < MathF.Abs(plain - (2f + step)) && (next - 2f) * step > 0f && MathF.Abs(next - 2f) <= MathF.Abs(step),
                $"by {step}: {next}");
        }
        // Near the wrap (a barrel level with the horizon) the lead stops at it: better than plain following, never past.
        foreach (var (rotation, wanted) in new[] { (0.3f, 0.1f), (5.9f, 6.05f), (6.2f, 6.25f) })
        {
            float plain = HeldAim.Next(rotation, wanted, Gain);
            float next = HeldAim.Next(rotation, HeldAim.Target(rotation, wanted, Gain), Gain);
            Check.AtMost(MathF.Abs(plain - wanted) + 1e-6f, MathF.Abs(next - wanted), $"from {rotation} to {wanted}: no worse than plain");
            Check.True((next - rotation) * (wanted - rotation) >= 0f && MathF.Abs(next - rotation) <= MathF.Abs(wanted - rotation) + 1e-5f,
                $"from {rotation} to {wanted}: toward it, not past it ({next})");
        }
    }

    [Test]
    public static void Target_AcrossTheWrapSendsTheWantedAngle()
    {
        // Across the wrap the game snaps to the target: the wanted angle itself is sent, and taken at once.
        float wanted = -0.05f;
        Check.Near(wanted, HeldAim.Target(0.1f, wanted, Gain), 1e-6f);
        Check.Near(HeldAim.WrapTwoPi(wanted), HeldAim.Next(0.1f, wanted, Gain), 1e-5f);
    }

    [Test]
    public static void Target_LeadsByABoundedAngle()
    {
        float target = HeldAim.Target(1f, 2f, Gain);
        Check.AtMost(HeldAim.MaxLead + 1e-5f, target - 2f, "no wild swing on a jump");
        float next = HeldAim.Next(1f, target, Gain);
        Check.True(next > 1f + Gain && next <= 2f, $"faster than plain following, never past it: {next}");
    }

    [Test]
    public static void Following_ATurningAimKeepsTheBarrelOnIt()
    {
        // The wanted angle turns at 2 rad/s: followed plainly the barrel trails it by (1 - k)/k ticks of turning.
        float plain = 0.5f, inverted = 0.5f;
        for (int tick = 1; tick <= 120; tick++)
        {
            float wanted = 0.5f + 2f * tick / 60f;
            plain = HeldAim.Next(plain, wanted, Gain);
            inverted = HeldAim.Next(inverted, HeldAim.Target(inverted, wanted, Gain), Gain);
        }
        float finalWanted = 0.5f + 2f * 120f / 60f;
        Check.AtLeast(0.05f, finalWanted - plain, "the game's own easing trails");
        Check.AtMost(1e-4f, MathF.Abs(finalWanted - inverted), "inverted, the barrel is on the angle");
    }

    [Test]
    public static void Facing_IsKeptOverheadAndLetGoPastTheSlack()
    {
        const float up = MathF.PI / 2f;
        Check.True(HeldAim.KeepsFacing(up, 1) && HeldAim.KeepsFacing(up, -1), "straight up: whichever way it faces");
        Check.True(HeldAim.KeepsFacing(up + 0.1f, 1), "a little past the vertical to the left: still facing right");
        Check.False(HeldAim.KeepsFacing(up + 0.4f, 1), "well to the left: it turns");
        Check.True(HeldAim.KeepsFacing(0.3f, 1) && !HeldAim.KeepsFacing(0.3f, -1), "level to the right");
    }

    [Test]
    public static void CursorReach_KeepsTheCursorOnTheFacingSideOfTheBand()
    {
        const float up = MathF.PI / 2f, far = 3000f;
        Check.Equal(far, HeldAim.CursorReach(0.4f, 1, keepFacing: true, 0f, far), "toward the facing side: far");
        Check.Equal(far, HeldAim.CursorReach(up + 0.4f, 1, keepFacing: false, 0f, far), "letting it turn: far");
        foreach (float lean in new[] { 0.002f, 0.05f, 0.2f, 0.25f })
        {
            float angle = up + lean, reach = HeldAim.CursorReach(angle, 1, keepFacing: true, 3f, far);
            float x = 3f + reach * MathF.Cos(angle);   // the cursor from the collider, display units
            Check.True(x >= -HeldAim.FacingBand * 0.5f - 1e-3f && reach > 1f, $"leaning {lean}: cursor at {x:0.0} px, {reach:0} px out");
        }
        // Facing left, the mirror.
        float left = HeldAim.CursorReach(up - 0.1f, -1, keepFacing: true, 0f, far);
        Check.True(-left * MathF.Cos(up - 0.1f) >= -HeldAim.FacingBand * 0.5f - 1e-3f);
    }

    [Test]
    public static void Mark_LiesAtTheTargetNotAWeaponsLengthShort()
    {
        // A revolver at a man standing 3 m away: the aim source at the shoulder, the muzzle 0.8 m ahead of it.
        var source = new System.Numerics.Vector2(0f, 1.5f);
        var head = new System.Numerics.Vector2(3.6f, 1.6f);
        float direction = MathF.Atan2(head.Y - source.Y, head.X - source.X);
        System.Numerics.Vector2 mark = HeldAim.Mark(source, direction, head);
        Check.AtMost(1e-4f, System.Numerics.Vector2.Distance(mark, head), "on the line through the target: the mark is the target");
        // The round's own line passes a few centimetres beside the cursor's: the mark is the cursor line's point nearest it.
        System.Numerics.Vector2 beside = HeldAim.Mark(source, direction + 0.03f, head);
        Check.AtMost(0.12f, System.Numerics.Vector2.Distance(beside, head), "beside it, not short of it");
        Check.Near(System.Numerics.Vector2.Distance(source, head), System.Numerics.Vector2.Distance(source, beside), 0.01f, "as far out as the target");
    }
}
