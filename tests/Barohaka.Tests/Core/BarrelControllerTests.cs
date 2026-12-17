using Barohaka.Core.Aim;
using Barohaka.Core.Mathematics;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class BarrelControllerTests
{
    // Vanilla turret values (Content/Items/Weapons): stiffness 2→50, damping 0.5→10, speed 1→8 rad/s by skill.
    private static readonly TurretDynamics LowSkill = new(2f, 0.5f, 1f, -MathF.PI, MathF.PI);
    private static readonly TurretDynamics HighSkill = new(50f, 10f, 8f, -MathF.PI, MathF.PI);

    [Test]
    public static void LowSkillSpring_OvershootsWithoutTheController()
    {
        var state = new BarrelState(0f, 0f);
        float peak = 0f;
        for (int tick = 0; tick < 1200; tick++)
        {
            state = LowSkill.Step(state, 0.5f);
            peak = MathF.Max(peak, state.Rotation);
        }
        Check.AtLeast(0.6f, peak, "the vanilla low-skill spring is underdamped");
    }

    [Test]
    public static void Controller_ReachesAStepWithoutOvershoot()
    {
        foreach (TurretDynamics dynamics in new[] { LowSkill, HighSkill })
        {
            var state = new BarrelState(0f, 0f);
            float peak = 0f;
            int settledAt = -1;
            for (int tick = 0; tick < 600; tick++)
            {
                float command = BarrelController.Command(dynamics, state, 0.5f, 0f);
                state = dynamics.Step(state, command);
                peak = MathF.Max(peak, state.Rotation);
                if (settledAt < 0 && MathF.Abs(state.Rotation - 0.5f) < 0.002f)
                {
                    settledAt = tick;
                }
            }
            Check.AtMost(0.5f + 0.004f, peak, $"no overshoot at speed {dynamics.MaxSpeed}");
            Check.AtLeast(0f, settledAt);
            // Physical floor: 0.5 rad at the top speed; allow the acceleration ramp on top of it.
            Check.AtMost(60f * (0.5f / dynamics.MaxSpeed) + 45f, settledAt, $"settles promptly at speed {dynamics.MaxSpeed}");
        }
    }

    [Test]
    public static void Controller_TracksAMovingReferenceWithoutLag()
    {
        const float rate = 0.4f;
        foreach (TurretDynamics dynamics in new[] { LowSkill, HighSkill })
        {
            var state = new BarrelState(0f, 0f);
            var naive = new BarrelState(0f, 0f);
            float worstLate = 0f, naiveLag = 0f;
            for (int tick = 0; tick < 900; tick++)
            {
                float reference = rate * tick * TurretDynamics.Tick;
                state = dynamics.Step(state, BarrelController.Command(dynamics, state, reference, rate));
                naive = dynamics.Step(naive, reference);
                if (tick > 300)
                {
                    float next = rate * (tick + 1) * TurretDynamics.Tick;
                    worstLate = MathF.Max(worstLate, MathF.Abs(Angle.Wrap(next - state.Rotation)));
                    naiveLag = MathF.Abs(Angle.Wrap(next - naive.Rotation));
                }
            }
            Check.AtMost(0.002f, worstLate, $"tracking error at speed {dynamics.MaxSpeed}");
            Check.AtLeast(0.05f, naiveLag, "pointing the cursor at the target lags behind it");
        }
    }

    [Test]
    public static void Controller_CompensatesTheOneTickCommandDelay()
    {
        TurretDynamics dynamics = HighSkill;
        var state = new BarrelState(0f, 0f);
        float pending = 0f;
        float worst = 0f;
        const float rate = 0.6f;
        for (int tick = 0; tick < 600; tick++)
        {
            float reference = rate * (tick + 1) * TurretDynamics.Tick;
            BarrelState predicted = BarrelController.Predict(dynamics, state, [pending]);
            float command = BarrelController.Command(dynamics, predicted, reference, rate);
            state = dynamics.Step(state, pending);
            pending = command;
            if (tick > 200)
            {
                worst = MathF.Max(worst, MathF.Abs(Angle.Wrap(rate * (tick + 1) * TurretDynamics.Tick - state.Rotation)));
            }
        }
        Check.AtMost(0.003f, worst);
    }

    [Test]
    public static void Controller_CorrectsASmallErrorQuickly()
    {
        // Weapons skill 50 with the visor's +25: degree of success (75 − 50 + 100) / 200 = 0.625.
        var dynamics = new TurretDynamics(2f + 48f * 0.625f, 0.5f + 9.5f * 0.625f, 1f + 7f * 0.625f, -MathF.PI, MathF.PI);
        float goal = MathF.PI / 9f; // 20°, a lead's typical jump when the lock takes a new target
        var state = new BarrelState(0f, 0f);
        float pending = 0f, peak = 0f;
        int settledAt = -1;
        for (int tick = 0; tick < 120; tick++)
        {
            BarrelState predicted = BarrelController.Predict(dynamics, state, [pending]);
            float command = BarrelController.Command(dynamics, predicted, goal, 0f);
            state = dynamics.Step(state, pending);
            pending = command;
            peak = MathF.Max(peak, state.Rotation);
            bool inside = MathF.Abs(goal - state.Rotation) <= 0.5f * MathF.PI / 180f;
            settledAt = inside ? (settledAt < 0 ? tick + 1 : settledAt) : -1;
        }
        Check.AtMost(goal + 0.004f, peak, "no overshoot");
        Check.AtLeast(1, settledAt);
        Check.AtMost(12, settledAt, "within half a degree in a fifth of a second, through the one-tick delay");
    }

    [Test]
    public static void Dynamics_ClampTheCommandIntoTheLimitsAndBounce()
    {
        var limited = new TurretDynamics(50f, 10f, 8f, -0.5f, 0.5f);
        Check.Near(0.5f, limited.ClampTarget(1.2f), 1e-6f);
        Check.Near(-0.5f, limited.ClampTarget(-2f), 1e-6f);
        var state = new BarrelState(0.49f, 6f);
        state = limited.Step(state, 0.5f);
        Check.Near(0.5f, state.Rotation, 1e-6f);
        Check.AtMost(0f, state.AngularVelocity, "hitting a limit bounces the velocity back");
    }
}

public static class BarrelControllerLimitTests
{
    // The railgun seen in the in-game scenario: arc 0.138..2.978 (native), low-skill spring.
    private static readonly TurretDynamics Railgun = new(9.14f, 1.91f, 2.04f, 0.138f, 2.978f);

    [Test]
    public static void LimitedArc_CommandNeverJumpsToTheOppositeLimit()
    {
        foreach (float start in new[] { 0.3f, 1.5f, 2.8f })
        {
            foreach (float goal in new[] { 0.2f, 1.0f, 2.1f, 2.9f })
            {
                var state = new BarrelState(start, 0f);
                for (int tick = 0; tick < 600; tick++)
                {
                    float command = BarrelController.Command(Railgun, state, goal, 0f);
                    Check.True(command >= Railgun.MinRotation - 1e-4f && command <= Railgun.MaxRotation + 1e-4f, $"command {command} inside the arc");
                    state = Railgun.Step(state, command);
                    // Braking commands may point back; what must never happen is passing the goal (a swing the wrong way).
                    Check.AtLeast(-0.004f, (goal - state.Rotation) * MathF.Sign(goal - start), $"start {start} goal {goal} tick {tick}: overshoot to {state.Rotation}");
                }
                Check.Near(goal, state.Rotation, 0.003f, $"start {start} goal {goal} settles");
            }
        }
    }
}

public static class WideArcTests
{
    // Native limits [0°, 270°]; barrel at 10°, reference 250°. A wrapped error (−120°) points out of the
    // arc; the game's arc-aware error goes the long way round (+240°), through the arc.
    private static readonly TurretDynamics Wide = new(50f, 10f, 8f, 0f, 1.5f * MathF.PI);

    [Test]
    public static void WideArc_ReachesAReferenceAcrossTheWrap()
    {
        var state = new BarrelState(10f * MathF.PI / 180f, 0f);
        float reference = 250f * MathF.PI / 180f;
        for (int tick = 0; tick < 900; tick++)
        {
            state = Wide.Step(state, BarrelController.Command(Wide, state, reference, 0f));
        }
        Check.Near(reference, state.Rotation, 0.003f);
    }
}
