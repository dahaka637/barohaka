using System.Numerics;
using Barohaka.Core.Ballistics;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class ThrowReleaseTests
{
    [Test]
    public static void Launch_FollowsTheGame()
    {
        Check.Near(new Vector2(10.5f, 0f), ThrowRelease.LaunchVelocity(Vector2.UnitX, 3.5f), 1e-4f, "ThrowForce × 3 along the aim");
        Check.Near(new Vector2(0f, -3.15f), ThrowRelease.LaunchVelocity(-Vector2.UnitY, 3.5f), 1e-4f, "straight down keeps 30 %");
        Vector2 downRight = Vector2.Normalize(new Vector2(1f, -1f));
        Check.Near(downRight * (3.5f * (1f - 0.70710677f * 0.7f) * 3f), ThrowRelease.LaunchVelocity(downRight, 3.5f), 1e-4f, "half way down");
        Check.Near(64f, ThrowRelease.LaunchVelocity(Vector2.UnitX, 100f).Length(), 1e-3f, "capped");
    }

    [Test]
    public static void Direction_AloneGoesToTheCursor()
    {
        Vector2 direction = ThrowRelease.Direction(Vector2.Zero, new Vector2(0f, 60f), new Vector2(800f, 60f), remote: false);
        Check.Near(Vector2.Normalize(new Vector2(800f, 60f)), direction, 1e-5f, "from the body's centre to the cursor");
    }

    [Test]
    public static void Direction_RemoteGoesWhereTheServerPutsTheCursor()
    {
        // Aim source 60 above the body, aim level: the server's cursor sits 500 out at that height, whatever the real
        // cursor's distance, so a far cursor throws higher than it looks and a near one lower.
        var source = new Vector2(0f, 60f);
        Vector2 far = ThrowRelease.Direction(Vector2.Zero, source, new Vector2(1600f, 60f), remote: true);
        Vector2 near = ThrowRelease.Direction(Vector2.Zero, source, new Vector2(200f, 60f), remote: true);
        Vector2 server = Vector2.Normalize(new Vector2(500f, 60f));
        Check.Near(server, far, 1e-5f, "far cursor");
        Check.Near(server, near, 1e-5f, "near cursor");
        Check.True(far.Y > Vector2.Normalize(new Vector2(1600f, 60f)).Y, "higher than the far cursor");
        Check.True(near.Y < Vector2.Normalize(new Vector2(200f, 60f)).Y, "lower than the near cursor");
        Check.Near(Vector2.Zero, ThrowRelease.Direction(Vector2.Zero, source, source, remote: true), 0f, "no aim, no direction");
    }

    [Test]
    public static void DropPoint_FollowsHoldableDrop()
    {
        Check.Near(new Vector2(1.15f, 2.08f), ThrowRelease.DropPoint(new Vector2(1f, 2f), new Vector2(0.7f, 1.8f)), 1e-5f, "half across, 1/2.5 up");
    }

    [Test]
    public static void TheTorsosFrame_FacesRight_AndALeftFacingBodyIsItsMirror()
    {
        var v = new Vector2(0.3f, 0.5f);
        Check.Near(v, ThrowRelease.ToTorsoFrame(v, torso: 0f, dir: 1f), 1e-6f, "upright, facing right: as it is");
        Check.Near(new Vector2(-0.3f, 0.5f), ThrowRelease.ToTorsoFrame(v, torso: 0f, dir: -1f), 1e-6f, "facing left: mirrored");
        Check.Near(new Vector2(0.5f, -0.3f), ThrowRelease.ToTorsoFrame(v, torso: MathF.PI / 2f, dir: 1f), 1e-5f, "the torso's turn taken out");
        foreach (float dir in new[] { 1f, -1f })
        {
            Check.Near(v, ThrowRelease.FromTorsoFrame(ThrowRelease.ToTorsoFrame(v, 0.7f, dir), 0.7f, dir), 1e-5f, "there and back");
        }
    }
}
