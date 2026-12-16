using System.Numerics;
using Barohaka.Core.Targeting;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class AimGlideTests
{
    [Test]
    public static void Share_StartsAndStopsGently()
    {
        Check.Equal(0f, AimGlide.Share(0.0));
        Check.Equal(0f, AimGlide.Share(-1.0));
        Check.Equal(0f, AimGlide.Share(double.NaN));
        Check.Equal(1f, AimGlide.Share(AimGlide.Seconds));
        Check.Equal(1f, AimGlide.Share(double.PositiveInfinity));
        Check.Near(0.5f, AimGlide.Share(AimGlide.Seconds / 2.0), 1e-5f, "halfway in half the time");
        Check.AtMost(0.01f, AimGlide.Share(AimGlide.Seconds * 0.1), "a gentle start");
        Check.AtLeast(0.99f, AimGlide.Share(AimGlide.Seconds * 0.9), "a gentle stop");
        float last = 0f;
        for (int i = 1; i <= 40; i++)
        {
            float share = AimGlide.Share(AimGlide.Seconds * i / 40.0);
            Check.True(share >= last, $"never back: step {i}");
            last = share;
        }
    }

    [Test]
    public static void Glide_CoversAJumpFromWhereTheAimWas()
    {
        var glide = new AimGlide();
        Check.Near(Vector2.Zero, glide.Remaining(0.0), 0f, "nothing under way");
        var jump = new Vector2(0.4f, -0.2f);
        glide.Begin(jump, 10.0);
        Check.Near(jump, glide.Remaining(10.0), 1e-6f, "at first the aim stays where it was");
        Check.Near(jump * 0.5f, glide.Remaining(10.0 + AimGlide.Seconds / 2.0), 1e-5f, "halfway");
        Check.Near(Vector2.Zero, glide.Remaining(10.0 + AimGlide.Seconds), 0f, "there");
        glide.Begin(jump, 20.0);
        glide.Stop();
        Check.Near(Vector2.Zero, glide.Remaining(20.05), 0f, "stopped: on the point at once");
        glide.Begin(new Vector2(float.NaN, 0f), 30.0);
        Check.Near(Vector2.Zero, glide.Remaining(30.0), 0f, "a way not finite is not taken");
    }

    [Test]
    public static void Glide_ANewMoveInFlightNeitherJumpsNorStops()
    {
        // The aim is the point aimed at less what remains; the point jumps again halfway through the first move.
        var glide = new AimGlide();
        var first = new Vector2(0.5f, 0f);
        var second = new Vector2(0f, 0.3f);
        const double Half = AimGlide.Seconds / 2.0, Dt = 1e-3;
        glide.Begin(first, 0.0);
        Vector2 before = first - glide.Remaining(Half);
        Vector2 speedBefore = (before - (first - glide.Remaining(Half - Dt))) / (float)Dt;
        glide.Begin(second, Half);
        Vector2 point = first + second;
        Vector2 after = point - glide.Remaining(Half);
        Vector2 speedAfter = (point - glide.Remaining(Half + Dt) - after) / (float)Dt;
        Check.Near(before, after, 1e-6f, "no jump");
        Check.AtLeast(4f, speedBefore.Length(), "halfway, the first move is at its fastest");
        Check.Near(speedBefore, speedAfter, 0.01f, "and it goes on as fast: no stop to start again");
        Check.Near(point, point - glide.Remaining(Half + AimGlide.Seconds), 0f, "both covered");
    }

    [Test]
    public static void Glide_CarriesOnAMoveWhenAllAreUnderWay()
    {
        var glide = new AimGlide();
        var way = new Vector2(0.1f, 0.05f);
        Vector2 point = Vector2.Zero;
        for (int i = 0; i < 6; i++)
        {
            double now = i * 0.01;
            Vector2 aim = point - glide.Remaining(now);
            point += way;
            glide.Begin(way, now);
            Check.Near(aim, point - glide.Remaining(now), 1e-5f, $"move {i}: no jump");
        }
        Check.Near(Vector2.Zero, glide.Remaining(0.05 + AimGlide.Seconds), 1e-6f, "all covered");
    }
}
