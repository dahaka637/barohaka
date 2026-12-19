using System.Numerics;
using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.Core.Mathematics;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class HoldOffsetTests
{
    /// <summary>
    /// A pistol held by the player, recorded in play (2026-12-16, aim-log.txt), facing left at a standing target: each tick
    /// the weapon's launch angle (degrees) and its muzzle from the aim source (cm), the aim solved from the muzzle as it
    /// was each tick. The arm settles, then the aim swings about 55° every half second and never settles.
    /// </summary>
    private static readonly (float Angle, float X, float Y)[] Recorded =
    [
        (-172.6f, -75f, -10f), (-172.1f, -76f, -9f), (-172.1f, -76f, -9f), (-171.5f, -76f, -9f), (-170.9f, -76f, -8f), (-170.9f, -76f, -8f),
        (-170.3f, -77f, -8f), (-169.9f, -77f, -8f), (-169.5f, -77f, -8f), (-169.5f, -77f, -8f), (-169.3f, -77f, -8f), (-169.2f, -77f, -8f),
        (-169.2f, -77f, -8f), (-169.2f, -77f, -9f), (-169.3f, -77f, -9f), (-169.4f, -77f, -9f), (-169.6f, -77f, -9f), (-169.8f, -76f, -9f),
        (-169.8f, -76f, -9f), (-170.1f, -74f, -9f), (-170.4f, -72f, -9f), (-170.6f, -71f, -9f), (-170.8f, -70f, -10f), (-171.0f, -70f, -10f),
        (-171.2f, -70f, -11f), (-171.5f, -70f, -11f), (-171.7f, -71f, -11f), (-171.7f, -71f, -11f), (-171.5f, -73f, -11f), (-170.9f, -76f, -11f),
        (-169.5f, -78f, -10f), (-166.9f, -80f, -11f), (-162.7f, -81f, -12f), (-157.5f, -81f, -15f), (-153.3f, -80f, -18f), (-151.7f, -78f, -21f),
        (-153.0f, -77f, -23f), (-156.3f, -76f, -23f), (-161.1f, -76f, -21f), (-161.1f, -76f, -21f), (-166.4f, -75f, -19f), (-171.3f, -74f, -16f),
        (-174.4f, -74f, -13f), (-175.0f, -73f, -10f), (-175.0f, -73f, -10f), (-173.7f, -73f, -9f), (-173.7f, -73f, -9f), (-171.6f, -72f, -10f),
        (-169.6f, -71f, -11f), (-168.3f, -70f, -11f), (-167.6f, -70f, -12f), (-167.1f, -71f, -13f), (-166.5f, -73f, -14f), (-165.2f, -76f, -15f),
        (-162.6f, -77f, -17f), (-157.5f, -78f, -19f), (-157.5f, -78f, -19f), (-151.2f, -78f, -23f), (-145.0f, -76f, -28f), (-140.2f, -74f, -33f),
        (-139.9f, -71f, -37f), (-143.3f, -70f, -39f), (-149.6f, -69f, -38f), (-159.1f, -69f, -35f), (178.2f, -68f, -25f), (170.9f, -67f, -16f),
        (170.9f, -67f, -16f), (170.8f, -67f, -9f), (170.8f, -67f, -9f), (174.2f, -68f, -5f), (176.3f, -70f, -3f), (-177.7f, -73f, -3f),
        (-171.4f, -76f, -3f), (-163.2f, -78f, -6f), (-153.6f, -79f, -12f), (-153.6f, -79f, -12f), (-145.0f, -79f, -19f), (-138.6f, -76f, -27f),
        (-136.2f, -74f, -33f), (-136.2f, -74f, -33f), (-137.1f, -72f, -37f), (-137.1f, -72f, -37f), (-139.6f, -70f, -40f), (-145.2f, -68f, -41f),
        (-145.2f, -68f, -41f), (-154.3f, -67f, -39f), (-154.3f, -67f, -39f), (-164.0f, -66f, -34f), (173.1f, -65f, -24f), (173.1f, -65f, -24f),
        (168.6f, -64f, -14f), (172.8f, -65f, -9f), (175.5f, -67f, -6f), (-179.6f, -70f, -5f), (-179.6f, -70f, -5f), (-174.4f, -73f, -5f),
        (-168.2f, -76f, -6f), (-168.2f, -76f, -6f), (-160.5f, -78f, -10f), (-151.7f, -79f, -16f), (-143.9f, -78f, -22f), (-143.9f, -78f, -22f),
        (-138.0f, -76f, -29f), (-138.0f, -76f, -29f), (-136.7f, -73f, -34f), (-138.3f, -71f, -38f), (-142.0f, -69f, -40f), (-142.0f, -69f, -40f),
        (-148.5f, -68f, -40f), (-158.5f, -67f, -36f), (177.4f, -66f, -26f), (170.5f, -65f, -16f), (171.5f, -66f, -10f), (171.5f, -66f, -10f),
        (174.7f, -67f, -7f), (176.6f, -69f, -5f), (-178.0f, -72f, -4f), (-172.1f, -75f, -4f), (-164.7f, -78f, -7f), (-155.6f, -79f, -12f),
        (-146.9f, -79f, -19f), (-140.1f, -77f, -26f), (-140.1f, -77f, -26f), (-136.4f, -74f, -32f), (-137.0f, -72f, -36f), (-139.5f, -70f, -39f),
        (-139.5f, -70f, -39f), (-144.9f, -68f, -40f), (-144.9f, -68f, -40f), (-153.3f, -67f, -39f), (-163.3f, -67f, -34f), (174.1f, -66f, -24f),
        (174.1f, -66f, -24f), (168.8f, -65f, -14f), (172.6f, -66f, -8f), (175.3f, -68f, -6f), (175.3f, -68f, -6f), (-179.4f, -70f, -5f),
        (-174.1f, -73f, -5f), (-167.8f, -76f, -6f), (-159.9f, -78f, -10f), (-151.3f, -79f, -16f), (-143.5f, -78f, -23f), (-137.8f, -75f, -30f),
        (-136.7f, -73f, -35f), (-138.5f, -71f, -38f), (-142.5f, -69f, -40f), (-149.1f, -68f, -39f), (-149.1f, -68f, -39f), (-159.4f, -67f, -36f),
        (176.7f, -66f, -26f), (170.1f, -65f, -16f), (171.8f, -66f, -10f), (174.8f, -67f, -6f), (174.8f, -67f, -6f), (176.7f, -69f, -4f),
        (-177.7f, -72f, -3f),
    ];

    private static Vector2 Measured((float Angle, float X, float Y) tick) =>
        Angle.Rotate(new Vector2(tick.X, tick.Y) / 100f, -tick.Angle * MathF.PI / 180f);

    private static float Solved(Vector2 offset)
    {
        // A fast straight round at where the target stood, from the aim source (the weapon's pivot).
        var target = new TargetMotion(new Vector2(-1.30f, -0.24f), Vector2.Zero, Vector2.Zero);
        var request = new AimRequest(new Launcher(Vector2.Zero, offset, Vector2.Zero, AngleArc.Full, StrikesWithinReach: true),
            new ShotModel(300f, GravityScale: 0f, InheritsCarrierVelocity: false), target, 0f, 3f, 0f);
        AimSolution solution = InterceptSolver.Solve(request);
        Check.True(solution.IsHit, $"{solution.Status}");
        return solution.Angle;
    }

    private static float Span(IReadOnlyList<float> angles) =>
        angles.Max(a => Angle.Delta(angles[0], a)) - angles.Min(a => Angle.Delta(angles[0], a));

    [Test]
    public static void Recorded_TheArmsSwingNoLongerMovesTheAim()
    {
        var hold = new HoldOffset();
        var weapon = new object();
        var raw = new List<float>();
        var held = new List<float>();
        foreach (var tick in Recorded)
        {
            Vector2 measured = Measured(tick);
            Vector2 offset = hold.Update(weapon, -1, tick.Angle * MathF.PI / 180f, measured);
            raw.Add(Solved(measured));
            if (hold.Learnt)
            {
                held.Add(Solved(offset));
                Check.Near(-0.058f, offset.Y, 0.01f, "learnt from the settled arm: the muzzle a few centimetres below the line");
            }
        }
        Check.AtLeast(20f * MathF.PI / 180f, Span(raw), "solved from the muzzle as it was, the aim swung with the arm");
        Check.True(held.Count > Recorded.Length / 2, "learnt early, while the arm was still");
        Check.AtMost(1f * MathF.PI / 180f, Span(held), "from the settled offset it stays put");
    }

    [Test]
    public static void Start_IsAlongTheBarrelUntilTheArmSettles()
    {
        var hold = new HoldOffset();
        var weapon = new object();
        var reading = new Vector2(0.7f, -0.1f);
        Check.Near(reading.Length(), hold.Update(weapon, 1, 0.3f, reading).X, 1e-5f);
        Check.Equal(0f, hold.Value.Y, "no sideways offset before the arm settles");
        Check.False(hold.Learnt);
        for (int i = 1; i < HoldOffset.Window; i++)
        {
            hold.Update(weapon, 1, 0.3f, reading);
        }
        Check.True(hold.Learnt, "still for a tenth of a second: learnt");
        Check.Near(reading.Y, hold.Value.Y, 1e-5f);

        // Turning: nothing learnt, the offset held.
        for (int i = 0; i < 20; i++)
        {
            hold.Update(weapon, 1, 0.3f + i * 0.05f, new Vector2(0.6f, 0.3f));
        }
        Check.Near(reading.Y, hold.Value.Y, 1e-5f, "a turning arm teaches nothing");
    }

    [Test]
    public static void AnotherWeaponOrSide_StartsOver()
    {
        var hold = new HoldOffset();
        var weapon = new object();
        for (int i = 0; i < HoldOffset.Window; i++)
        {
            hold.Update(weapon, 1, 0f, new Vector2(0.7f, -0.1f));
        }
        Check.True(hold.Learnt);
        hold.Update(weapon, -1, 0f, new Vector2(0.7f, 0.1f));
        Check.False(hold.Learnt, "facing the other way, the weapon is mirrored");
        Check.Equal(0f, hold.Value.Y);
        for (int i = 0; i < HoldOffset.Window; i++)
        {
            hold.Update(weapon, -1, 0f, new Vector2(0.7f, 0.1f));
        }
        hold.Update(new object(), -1, 0f, new Vector2(0.5f, 0f));
        Check.False(hold.Learnt, "another weapon");
    }

    [Test]
    public static void AHeldRound_LeavesFromTheBarrelTurnedToThePoint_PastABodyInFrontOfTheShooter()
    {
        // Projectile.Shoot launches from the barrel unless a wall stands between the aim source and it: a crewmate held as
        // a shield between them is passed, so a sight test starts at the barrel, not at the shoulder behind the shield.
        var launcher = new Launcher(new Vector2(10f, 5f), new Vector2(0.6f, 0f), Vector2.Zero, AngleArc.Full, StrikesWithinReach: true);
        Check.Near(new Vector2(10f, 5.6f), launcher.LaunchToward(new Vector2(10f, 20f), walled: false), 1e-4f, "turned to the point, at the hold's length");
        Check.Near(new Vector2(10f, 5f), launcher.LaunchToward(new Vector2(10f, 20f), walled: true), 1e-4f, "a wall before the barrel: from the aim source");
        Check.Near(new Vector2(10f, 5f), launcher.LaunchToward(new Vector2(10.3f, 5f), walled: false), 1e-4f, "a point nearer than the barrel: from the aim source");
    }
}
