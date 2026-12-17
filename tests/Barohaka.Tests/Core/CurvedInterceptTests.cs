using System.Numerics;
using Barohaka.Core.Ballistics;
using Barohaka.Core.Mathematics;
using Barohaka.Tests.Runner;
using Barohaka.Tests.Fixtures;

namespace Barohaka.Tests.Core;

/// <summary>Sinking rounds (coilgun, railgun, flak) on targets that move and accelerate, as a turret meets them tick after tick.</summary>
public static class CurvedInterceptTests
{
    /// <summary>Half the hit radius of a mid-sized creature (1 m), as the aim passes it.</summary>
    private const float AcceptMiss = 0.5f;

    private static AimRequest Request(Vector2 target, Vector2 velocity, Vector2 acceleration, float density, float warmTime = -1f, float warmAngle = float.NaN) =>
        new(new Launcher(Vector2.Zero, new Vector2(1.5f, 0f), Vector2.Zero, AngleArc.Full), new ShotModel(60.8f, Density: density),
            new TargetMotion(target, velocity, acceleration), 0.05f, 12f, WarmFlightTime: warmTime, WarmAngle: warmAngle, AcceptMiss: AcceptMiss);

    [Test]
    public static void AcceleratingTargets_AreSolvedOrNamed_NeverLeftUnconverged()
    {
        var random = new Lcg(41);
        int hits = 0, failures = 0;
        var failed = new List<string>();
        for (int i = 0; i < 300; i++)
        {
            float distance = random.Range(20f, 110f);
            Vector2 target = Angle.Direction(random.Range(-MathF.PI, MathF.PI)) * distance;
            Vector2 velocity = Angle.Direction(random.Range(-MathF.PI, MathF.PI)) * random.Range(0f, 10f);
            Vector2 acceleration = Angle.Direction(random.Range(-MathF.PI, MathF.PI)) * random.Range(0f, 15f);
            AimRequest request = Request(target, velocity, acceleration, random.Range(15f, 35f));
            AimSolution solution = InterceptSolver.Solve(request);
            if (solution.Status == AimStatus.Hit)
            {
                hits++;
                Check.AtMost(AcceptMiss + 0.05f, InterceptSolverTests.MissOf(request, solution), $"case {i} really meets the target");
            }
            else if (solution.Status is not (AimStatus.OutOfRange or AimStatus.Outrun))
            {
                failures++;
                failed.Add($"#{i} {solution.Status} d={distance:0} v={velocity.Length():0} a={acceleration.Length():0}");
            }
        }
        Check.Equal(0, failures, $"hits {hits}; failed: {string.Join("; ", failed.Take(6))}");
    }

    [Test]
    public static void TickAfterTick_TheWarmAngleConvergesInAFewIterations()
    {
        var iterations = new List<int>();
        float warmTime = -1f, warmAngle = float.NaN;
        for (int tick = 0; tick < 120; tick++)
        {
            float t = tick / 60f;
            Vector2 target = new Vector2(70f, 30f) + new Vector2(-4f, 2f) * t + new Vector2(0.5f, -1f) * (0.5f * t * t);
            Vector2 velocity = new Vector2(-4f, 2f) + new Vector2(0.5f, -1f) * t;
            AimSolution solution = InterceptSolver.Solve(Request(target, velocity, new Vector2(0.5f, -1f), 30f, warmTime, warmAngle));
            Check.True(solution.Status == AimStatus.Hit, $"tick {tick}: {solution.Status}");
            iterations.Add(solution.Iterations);
            (warmTime, warmAngle) = (solution.FlightTime, solution.Angle);
        }
        iterations.Sort();
        Check.AtMost(2f, iterations[iterations.Count / 2], $"median of {string.Join(",", iterations)}");
    }

    [Test]
    public static void AJumpBesideTheRoot_DoesNotHideIt()
    {
        // Found by review (random seed 7, case 340): the miss jumps between 0.05 and 0.10 rad off the seed and the root lies
        // just past it, at 0.147; a bracket formed across the jump used to close on it and call a reachable target out of range.
        var request = new AimRequest(new Launcher(Vector2.Zero, new Vector2(1.5f, 0f), Vector2.Zero, AngleArc.Full),
            new ShotModel(25.341972f, Density: 24.724346f),
            new TargetMotion(new Vector2(77.11126f, 64.76275f), new Vector2(-5.0050836f, -11.766033f), new Vector2(5.114477f, -7.382218f)),
            0.05f, 10.463713f, AcceptMiss: AcceptMiss);
        AimSolution solution = InterceptSolver.Solve(request);
        Check.Equal(AimStatus.Hit, solution.Status);
        Check.AtMost(AcceptMiss + 0.05f, InterceptSolverTests.MissOf(request, solution));
    }
}
