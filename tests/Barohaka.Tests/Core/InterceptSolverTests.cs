using System.Numerics;
using Barohaka.Core.Ballistics;
using Barohaka.Core.Mathematics;
using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class InterceptSolverTests
{
    private static AimRequest Request(Vector2 target, Vector2 targetVelocity, ShotModel? shot = null, Vector2 carrier = default,
        Vector2 muzzleOffset = default, float offset = 0f, AngleArc? arc = null) =>
        new(new Launcher(Vector2.Zero, muzzleOffset, carrier, arc ?? AngleArc.Full), shot ?? new ShotModel(40f),
            new TargetMotion(target, targetVelocity, Vector2.Zero), offset, 12f);

    /// <summary>Flies the solved shot with the exact integrator and returns how close it passes the moving target.</summary>
    public static float MissOf(in AimRequest request, in AimSolution solution) => Miss(request, solution);

    private static float Miss(in AimRequest request, in AimSolution solution)
    {
        Vector2 direction = Angle.Direction(solution.Angle);
        var state = new FlightState(request.Launcher.MuzzleAt(solution.Angle),
            FlightIntegrator.LaunchVelocity(request.Shot, direction, request.Launcher.CarrierVelocity));
        float best = float.MaxValue;
        for (int tick = 1; tick <= 900 && state.IsLive; tick++)
        {
            Vector2 previous = state.Position;
            FlightIntegrator.Step(ref state, request.Shot, request.SubmergedFraction);
            float start = (tick - 1) * GamePhysics.TickSeconds + request.TimeOffset;
            best = MathF.Min(best, Vectors.ClosestApproach(previous, state.Position,
                request.Target.At(start), request.Target.At(start + GamePhysics.TickSeconds), out _));
        }
        return best;
    }

    [Test]
    public static void StillTarget_AimsStraightAtIt()
    {
        var request = Request(new Vector2(80f, 30f), Vector2.Zero);
        AimSolution solution = InterceptSolver.Solve(request);
        Check.True(solution.IsHit);
        Check.Near(Angle.Of(new Vector2(80f, 30f)), solution.Angle, 1e-4f);
        Check.True(StraightFlight.TryTimeToDistance(40f, request.Shot, new Vector2(80f, 30f).Length(), 12f, out float expected));
        Check.Near(expected, solution.FlightTime, 1e-3f);
    }

    [Test]
    public static void MovingTargets_AreMetByTheSimulatedRound()
    {
        var random = new Lcg(7);
        int solved = 0;
        for (int i = 0; i < 400; i++)
        {
            float distance = random.Range(5f, 150f);
            float bearing = random.Range(-MathF.PI, MathF.PI);
            Vector2 target = Angle.Direction(bearing) * distance;
            Vector2 velocity = Angle.Direction(random.Range(-MathF.PI, MathF.PI)) * random.Range(0f, 12f);
            Vector2 carrier = Angle.Direction(random.Range(-MathF.PI, MathF.PI)) * random.Range(0f, 8f);
            Vector2 muzzle = new(random.Range(0f, 2f), random.Range(-0.3f, 0.3f));
            var request = Request(target, velocity, new ShotModel(random.Range(25f, 60f)), carrier, muzzle, random.Range(0f, 0.2f));
            AimSolution solution = InterceptSolver.Solve(request);
            if (!solution.IsHit)
            {
                Check.True(solution.Status is AimStatus.OutOfRange or AimStatus.Outrun or AimStatus.TooClose, $"case {i}: {solution.Status} target {target} v {velocity} carrier {carrier} speed {request.Shot.LaunchSpeed} off {request.TimeOffset}");
                continue;
            }
            solved++;
            Check.AtMost(0.05f, Miss(request, solution), $"case {i}");
            Check.AtMost(10f, solution.Iterations, $"case {i} converges quickly"); // cap is 16
        }
        Check.AtLeast(250f, solved, "most random scenarios are reachable"); // 280 of 400 with damping (slow rounds fall short at 150 m)
    }

    [Test]
    public static void SinkingRound_IsAimedAboveTheTarget()
    {
        var shot = new ShotModel(35f, Density: 16f);
        var request = Request(new Vector2(90f, 0f), new Vector2(0f, 3f), shot);
        AimSolution solution = InterceptSolver.Solve(request);
        Check.True(solution.IsHit, $"status {solution.Status}");
        Check.AtLeast(0.001f, solution.Angle, "a sinking round must be launched upward");
        Check.AtMost(InterceptSolver.CurvedMissTolerance * 1.5f, Miss(request, solution));
    }

    [Test]
    public static void RoundInDryAir_FallsAndIsCompensated()
    {
        var request = Request(new Vector2(25f, 0f), Vector2.Zero, new ShotModel(30f, InheritsCarrierVelocity: false)) with { SubmergedFraction = 0f };
        AimSolution solution = InterceptSolver.Solve(request);
        Check.True(solution.IsHit, $"status {solution.Status}");
        Check.AtLeast(0.01f, solution.Angle);
        Check.AtMost(InterceptSolver.CurvedMissTolerance * 1.5f, Miss(request, solution));
    }

    [Test]
    public static void TargetBeyondReach_FailsFastAsOutOfRange()
    {
        var request = Request(new Vector2(4000f, 0f), Vector2.Zero, new ShotModel(20f));
        AimSolution solution = InterceptSolver.Solve(request);
        Check.Equal(AimStatus.OutOfRange, solution.Status);
        Check.AtMost(2f, solution.Iterations, "an unreachable distance is rejected on the first profile walk");
    }

    [Test]
    public static void FusedRound_ReachesAsFarAsItsFragments()
    {
        // A flak-like bolt: 70 sim/s, bursts after 0.25 s (about 17 m), fragments fly on about 15 m.
        var request = Request(new Vector2(25f, 0f), Vector2.Zero, new ShotModel(70f)) with { HorizonSeconds = 0.25f };
        Check.Equal(AimStatus.OutOfRange, InterceptSolver.Solve(request).Status, "past the fuse without fragments");
        AimSolution burst = InterceptSolver.Solve(request with { BurstReach = 15f });
        Check.Equal(AimStatus.Hit, burst.Status, "within the fragments' reach");
        Check.Near(0f, burst.Angle, 1e-3f, "aimed at the target");
        Check.Near(0.25f, burst.FlightTime, 1e-5f, "bursts at the fuse");
        Check.Equal(AimStatus.OutOfRange, InterceptSolver.Solve(request with { BurstReach = 15f, Target = new TargetMotion(new Vector2(60f, 0f), Vector2.Zero, Vector2.Zero) }).Status,
            "beyond the fragments too");
    }

    [Test]
    public static void TargetOutsideTheArc_IsReportedSo()
    {
        var request = Request(new Vector2(-60f, 0f), Vector2.Zero, arc: new AngleArc(0f, 0.8f));
        Check.Equal(AimStatus.OutsideArc, InterceptSolver.Solve(request).Status);
    }

    [Test]
    public static void Hitscan_AimsAtTheLatencyShiftedPosition()
    {
        var shot = new ShotModel(0f, Hitscan: true, HitscanRange: 300f);
        var request = Request(new Vector2(100f, 0f), new Vector2(0f, 10f), shot, offset: 0.1f);
        AimSolution solution = InterceptSolver.Solve(request);
        Check.True(solution.IsHit);
        Check.Near(Angle.Of(new Vector2(100f, 1f)), solution.Angle, 1e-4f);
        Check.Equal(AimStatus.OutOfRange, InterceptSolver.Solve(Request(new Vector2(400f, 0f), Vector2.Zero, shot)).Status);
    }

    [Test]
    public static void InvalidInput_IsRejected()
    {
        Check.Equal(AimStatus.Invalid, InterceptSolver.Solve(Request(new Vector2(float.NaN, 0f), Vector2.Zero)).Status);
        Check.Equal(AimStatus.Invalid, InterceptSolver.Solve(Request(new Vector2(10f, 0f), Vector2.Zero, new ShotModel(0f))).Status);
    }

    [Test]
    public static void WarmStart_ConvergesInOneOrTwoIterations()
    {
        var request = Request(new Vector2(120f, 20f), new Vector2(-4f, 2f));
        AimSolution cold = InterceptSolver.Solve(request);
        AimSolution warm = InterceptSolver.Solve(request with { WarmFlightTime = cold.FlightTime });
        Check.True(warm.IsHit);
        Check.AtMost(2f, warm.Iterations);
    }
}

public static class CurvedSolverTests
{
    [Test]
    public static void DenseRounds_ConvergeOnMovingTargets()
    {
        var random = new Lcg(23);
        int hits = 0, unreachable = 0, failures = 0;
        var failed = new List<string>();
        for (int i = 0; i < 300; i++)
        {
            float distance = random.Range(8f, 120f);
            Vector2 target = Angle.Direction(random.Range(-MathF.PI, MathF.PI)) * distance;
            Vector2 velocity = Angle.Direction(random.Range(-MathF.PI, MathF.PI)) * random.Range(0f, 10f);
            Vector2 carrier = Angle.Direction(random.Range(-MathF.PI, MathF.PI)) * random.Range(0f, 6f);
            var shot = new ShotModel(80f, Density: random.Range(12f, 40f));
            var request = new AimRequest(new Launcher(Vector2.Zero, new Vector2(1.5f, 0f), carrier, AngleArc.Full), shot,
                new TargetMotion(target, velocity, Vector2.Zero), 0.02f, 12f);
            AimSolution solution = InterceptSolver.Solve(request);
            switch (solution.Status)
            {
                case AimStatus.Hit:
                    hits++;
                    Check.AtMost(InterceptSolver.CurvedMissTolerance * 2f, InterceptSolverTests.MissOf(request, solution), $"curved case {i} really meets the target");
                    break;
                case AimStatus.OutOfRange or AimStatus.Outrun: unreachable++; break;
                default: failures++; failed.Add($"#{i} {solution.Status} d={distance:0} v={velocity} ρ={shot.Density:0}"); break;
            }
        }
        Check.AtMost(3f, failures, $"hits {hits}, unreachable {unreachable}; failed: {string.Join("; ", failed.Take(6))}");
    }
}

public static class CloseRangeSolverTests
{
    [Test]
    public static void CloseTargets_AreSolvedOrNamedNeverNonConverged()
    {
        var random = new Lcg(31);
        var failed = new List<string>();
        foreach (float density in new[] { 10f, 30f })
        {
            for (int i = 0; i < 300; i++)
            {
                float distance = random.Range(0.5f, 8f);
                Vector2 target = Angle.Direction(random.Range(-MathF.PI, MathF.PI)) * distance;
                Vector2 velocity = Angle.Direction(random.Range(-MathF.PI, MathF.PI)) * random.Range(0f, 10f);
                var request = new AimRequest(new Launcher(Vector2.Zero, new Vector2(2.5f, 0f), Vector2.Zero, AngleArc.Full), new ShotModel(80f, Density: density),
                    new TargetMotion(target, velocity, Vector2.Zero), 0.02f, 12f);
                AimSolution solution = InterceptSolver.Solve(request);
                if (solution.Status is AimStatus.NoConvergence or AimStatus.Invalid)
                {
                    failed.Add($"ρ={density} d={distance:0.00} v={velocity} {solution.Status}");
                }
            }
        }
        Check.Equal(0, failed.Count, string.Join("; ", failed.Take(8)));
    }
}
