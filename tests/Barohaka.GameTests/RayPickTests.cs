using Barohaka.World;
using Barohaka.Tests.Runner;
using FarseerPhysics;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using PhysicsWorld = FarseerPhysics.Dynamics.World;

namespace Barohaka.GameTests;

/// <summary>The aim's ray against the game's own physics engine: what the game's Submarine.PickBody finds, without allocating.</summary>
public static class RayPickTests
{
    private static readonly Func<Fixture, bool> Everything = static _ => true;

    /// <summary>Two walls across a ray along +X, at x = 5 and x = 10, and a box around the origin.</summary>
    private static (PhysicsWorld World, Body Near, Body Far, Body Around) Scene()
    {
        var world = new PhysicsWorld(Vector2.Zero);
        Body near = world.CreateRectangle(0.5f, 4f, 1f, new Vector2(5f, 0f), 0f, BodyType.Static, Category.Cat1, Category.All);
        Body far = world.CreateRectangle(0.5f, 4f, 1f, new Vector2(10f, 0f), 0f, BodyType.Static, Category.Cat8, Category.All);
        Body around = world.CreateRectangle(1f, 1f, 1f, Vector2.Zero, 0f, BodyType.Static, Category.Cat1, Category.All);
        world.Step(1f / 60f);
        return (world, near, far, around);
    }

    [Test]
    public static void TheNearestThatCounts_IsMet()
    {
        var (world, near, far, around) = Scene();
        var pick = new RayPick();
        Check.True(pick.Nearest(world, new Vector2(1f, 0f), new Vector2(20f, 0f), Everything, Category.All, allowInside: false) == near, "the first wall");
        Check.Near(4.75f, pick.Point.X, 1e-3f, "its face");
        Check.Near((4.75f - 1f) / 19f, pick.Fraction, 1e-4f);
        Check.True(pick.Nearest(world, new Vector2(1f, 0f), new Vector2(20f, 0f), f => f.Body != near, Category.All, false) == far, "what the filter passes over is not met");
        Check.True(pick.Nearest(world, new Vector2(1f, 0f), new Vector2(20f, 0f), Everything, Category.Cat8, false) == far, "the category is the broad phase's");
        Check.True(pick.Nearest(world, new Vector2(1f, 2.5f), new Vector2(20f, 2.5f), Everything, Category.All, false) is null, "above both: nothing");
        Check.Near(20f, pick.Point.X, 1e-4f, "nothing met: the end");
        Check.Near(1f, pick.Fraction, 1e-6f);
        _ = around;
    }

    [Test]
    public static void AStartInside_IsMetOnlyWhenAllowed()
    {
        var (world, near, _, around) = Scene();
        var pick = new RayPick();
        Check.True(pick.Nearest(world, Vector2.Zero, new Vector2(20f, 0f), Everything, Category.All, allowInside: true) == around, "a muzzle pressed into a wall");
        Check.Near(0f, pick.Fraction, 1e-6f);
        Check.True(pick.Nearest(world, Vector2.Zero, new Vector2(20f, 0f), Everything, Category.All, allowInside: false) == near, "else what is ahead");
    }

    [Test]
    public static void ARay_AllocatesNothing()
    {
        var (world, _, _, _) = Scene();
        var pick = new RayPick();
        for (int i = 0; i < 200; i++) // warm up both ways (the engine's stacks grow once, the methods compile)
        {
            pick.Nearest(world, new Vector2(1f, 0f), new Vector2(20f, 0f), Everything, Category.All, allowInside: i % 2 == 0);
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            pick.Nearest(world, new Vector2(1f, 0f), new Vector2(20f, 0f), Everything, Category.All, allowInside: i % 2 == 0);
        }
        Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before, "the aim casts dozens a tick");
    }
}
