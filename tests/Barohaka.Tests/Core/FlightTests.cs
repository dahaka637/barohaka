using System.Numerics;
using Barohaka.Core.Ballistics;
using Barohaka.Core.Mathematics;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class FlightTests
{
    [Test]
    public static void SubmergedOnStep_LagsTheWaterByOneTick()
    {
        // Air, air, then water: the first step in the water still flies as in air (the game's flag is a tick old), and
        // the first step back in the air already does (inside a room the forces stop at the surface).
        Func<Vector2, float> water = point => point.X >= 2f ? 1f : 0f;
        float flag = water(Vector2.Zero);
        float[] seen = new float[5];
        float[] xs = [0f, 1f, 2f, 3f, 1.5f];
        for (int i = 0; i < xs.Length; i++)
        {
            seen[i] = FlightIntegrator.SubmergedOnStep(water, new Vector2(xs[i], 0f), ref flag);
        }
        Check.Equal(0f, seen[0]);
        Check.Equal(0f, seen[1]);
        Check.Equal(0f, seen[2], "just in: still the air's step");
        Check.Equal(1f, seen[3]);
        Check.Equal(0f, seen[4], "back in the air: no water forces");
    }

    [Test]
    public static void DefaultRound_IsNeutrallyBuoyantUnderwater()
    {
        var model = new ShotModel(40f);
        Check.True(model.IsStraightUnderwater);
        Check.Near(0f, model.SubmergedNetLift, 1e-4f);
        Check.Near(0.01f, model.SubmergedDragK, 1e-6f, "drag 0.1 · bullet 0.1 · 10/density");
    }

    [Test]
    public static void DenseRound_Sinks()
    {
        var model = new ShotModel(40f, Density: 20f);
        Check.False(model.IsStraightUnderwater);
        Check.AtMost(-4f, model.SubmergedNetLift);
    }

    [Test]
    public static void StraightRound_KeepsItsDirection()
    {
        var model = new ShotModel(45f);
        Vector2 direction = Vector2.Normalize(new Vector2(3f, -1f));
        var state = new FlightState(Vector2.Zero, direction * 45f);
        for (int tick = 0; tick < 400 && state.IsLive; tick++)
        {
            FlightIntegrator.Step(ref state, model, 1f);
            Check.AtMost(1e-3f, MathF.Abs(Vectors.Cross(direction, state.Position)) / MathF.Max(state.Position.Length(), 1f));
        }
    }

    [Test]
    public static void StraightProfile_MatchesTheIntegratorTickForTick()
    {
        foreach (float speed in new[] { 12f, 30f, 60.8f })
        {
            var model = new ShotModel(speed);
            var state = new FlightState(Vector2.Zero, new Vector2(speed, 0f));
            for (int tick = 1; tick <= 600 && state.IsLive; tick++)
            {
                FlightIntegrator.Step(ref state, model, 1f);
                float time = tick * GamePhysics.TickSeconds;
                Check.True(StraightFlight.TryTimeToDistance(speed, model, state.Position.X, 30f, out float seconds));
                Check.Near(time, seconds, 1e-3f, $"speed {speed}, tick {tick}");
            }
        }
    }

    [Test]
    public static void Damping_ScalesTheVelocityEveryTickLikeFarseer()
    {
        // In dry air with no gravity the only effect left is Island.Solve's v *= 1 - dt·damping.
        var model = new ShotModel(30f, GravityScale: 0f);
        var state = new FlightState(Vector2.Zero, new Vector2(30f, 0f));
        for (int tick = 0; tick < 60; tick++)
        {
            FlightIntegrator.Step(ref state, model, 0f);
        }
        Check.Near(30f * MathF.Pow(1f - GamePhysics.TickSeconds * 0.1f, 60), state.Velocity.X, 1e-3f);
        var undamped = new FlightState(Vector2.Zero, new Vector2(30f, 0f));
        for (int tick = 0; tick < 60; tick++)
        {
            FlightIntegrator.Step(ref undamped, model with { LinearDamping = 0f }, 0f);
        }
        Check.Near(30f, undamped.Velocity.X, 1e-4f);
    }

    [Test]
    public static void RopeRound_TakesTheIntegratorAndItsSourceRidesTheCarrier()
    {
        var model = new ShotModel(50f, RopePull: 6.25f, RopeLength: 20f);
        Check.False(model.IsStraightUnderwater, "the pull points at the pivot, off a straight path in general");
        // A source moving with the round keeps the rope slack forever: no snap, and the pull keeps acting.
        var riding = new FlightState(Vector2.Zero, new Vector2(50f, 0f)) { OriginVelocity = new Vector2(40f, 0f) };
        var still = new FlightState(Vector2.Zero, new Vector2(50f, 0f));
        for (int tick = 0; tick < 60; tick++)
        {
            FlightIntegrator.Step(ref riding, model, 1f);
            FlightIntegrator.Step(ref still, model, 1f);
        }
        Check.True(still.RopeSnapped);
        Check.False(riding.RopeSnapped, "the source kept up with the round");
        Check.Near(40f, riding.Origin.X, 0.01f);
    }

    [Test]
    public static void RopeRound_ArrivesLaterAndStopsBeingPulledWhenTheRopeSnaps()
    {
        var free = new ShotModel(50f, Density: 20f);
        var roped = free with { RopePull = 6.25f, RopeLength = 20f };
        var a = new FlightState(Vector2.Zero, new Vector2(50f, 0f));
        var b = a;
        float deficitAtSnap = float.NaN;
        for (int tick = 0; tick < 90; tick++)
        {
            FlightIntegrator.Step(ref a, free, 1f);
            FlightIntegrator.Step(ref b, roped, 1f);
            if (b.RopeSnapped && float.IsNaN(deficitAtSnap))
            {
                deficitAtSnap = a.Velocity.X - b.Velocity.X;
            }
        }
        Check.True(b.RopeSnapped);
        Check.Near(6.25f * 0.42f, deficitAtSnap, 0.3f, "≈ pull × the time to reach 20 m");
        Check.AtMost(deficitAtSnap + 0.05f, a.Velocity.X - b.Velocity.X, "no more pull after the snap (drag even narrows the gap)");
        Check.AtLeast(0.5f, a.Position.X - b.Position.X, "the roped round lags behind");
    }

    [Test]
    public static void StraightProfile_StopsWhereTheRoundDies()
    {
        var model = new ShotModel(20f);
        float reach = StraightFlight.Reach(20f, model, 60f);
        var state = new FlightState(Vector2.Zero, new Vector2(20f, 0f));
        while (state.IsLive)
        {
            FlightIntegrator.Step(ref state, model, 1f);
        }
        Check.Near(state.Position.X, reach, 0.5f, "reach equals the integrator's last live distance");
        Check.False(StraightFlight.TryTimeToDistance(20f, model, reach + 1f, 60f, out _));
    }

    [Test]
    public static void Launch_AddsCarrierVelocityOnlyBelowTheGameLimit()
    {
        var model = new ShotModel(40f);
        Check.Near(new Vector2(45f, 0f), FlightIntegrator.LaunchVelocity(model, Vector2.UnitX, new Vector2(5f, 0f)), 1e-4f);
        Check.Near(new Vector2(40f, 0f), FlightIntegrator.LaunchVelocity(model, Vector2.UnitX, new Vector2(25f, 0f)), 1e-4f,
            "65 sim/s exceeds sqrt(3686.4), so the game drops the carrier velocity");
        Check.Near(new Vector2(60.8f, 0f), FlightIntegrator.LaunchVelocity(new ShotModel(90f, InheritsCarrierVelocity: false), Vector2.UnitX, default), 1e-4f,
            "launch speed is capped at 60.8");
    }
}
