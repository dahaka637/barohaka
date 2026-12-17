using Barohaka.Core.Aim;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class CommandsInFlightTests
{
    // A bot at weapons 50 with the visor's +25 (degree of success 0.625).
    private static readonly TurretDynamics Spring = new(2f + 48f * 0.625f, 0.5f + 9.5f * 0.625f, 1f + 7f * 0.625f, -MathF.PI, MathF.PI);
    private const float Dt = 1f / 60f;

    /// <summary>
    /// The game as a bot drives it: what the AI asks in tick N reaches the periscope in N+1 and the turret's spring in the
    /// update of N+2. Returns the largest error over the last second of three, degrees, against a lead moving at <paramref name="rate"/>.
    /// </summary>
    private static float SteadyError(float start, float rate, out float worstShotMismatch)
    {
        var flight = new CommandsInFlight();
        var barrel = new BarrelState(0f, 0f);
        var game = new Queue<float>([0f, 0f]); // what the game has on its way to the spring
        float worst = 0f;
        worstShotMismatch = 0f;
        for (int tick = 0; tick < 180; tick++)
        {
            float now = tick * Dt;
            // The AI's step: the command for when it lands, two ticks on (the reference in world angles, the native negated).
            var (planned, shot) = flight.Plan(Spring, barrel, new Steering(-(start + rate * (now + CommandsInFlight.DelaySeconds)), -rate));
            float command = planned!.Value;
            flight.Push(command);
            game.Enqueue(command);
            // The turret's update: the command asked two ticks ago.
            barrel = Spring.Step(barrel, game.Dequeue());
            if (tick >= 2)
            {
                worstShotMismatch = MathF.Max(worstShotMismatch, MathF.Abs(shot.Rotation - barrel.Rotation));
            }
            if (tick >= 120)
            {
                worst = MathF.Max(worst, MathF.Abs(start + rate * (now + Dt) - barrel.Rotation));
            }
        }
        return worst * 180f / MathF.PI;
    }

    [Test]
    public static void TwoCommandsInFlight_TheBarrelSettlesOnAStillLead()
    {
        Check.AtMost(0.05f, SteadyError(start: MathF.PI / 6f, rate: 0f, out _), "no lasting swing on a still target");
    }

    [Test]
    public static void TwoCommandsInFlight_TheBarrelFollowsACrossingLead()
    {
        Check.AtMost(0.05f, SteadyError(start: 0.2f, rate: 0.5f, out _), "a target crossing at 0.5 rad/s");
    }

    [Test]
    public static void TheNextShot_LeavesWithTheBarrelPredicted()
    {
        SteadyError(start: 0.4f, rate: 0.3f, out float mismatch);
        Check.AtMost(1e-5f, mismatch, "the round fired at the next use leaves with the barrel the veto judged");
    }
}
