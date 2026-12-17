using System.Diagnostics;
using Barohaka.Client.World.Throws;
using Barohaka.Tests.Runner;
using FarseerPhysics;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using PhysicsWorld = FarseerPhysics.Dynamics.World;

namespace Barohaka.GameTests;

/// <summary>The throw simulator against the game's own physics engine (Farseer, with the game's settings).</summary>
public static class ThrowSimulatorTests
{
    private const Category Solid = Category.Cat1 | Category.Cat3 | Category.Cat8;

    /// <summary>
    /// For the game tests: the engine with the game's settings, a grenade's box thrown in a small room. It flies over a
    /// platform (in flight it ignores them), strikes the far wall and rests on the floor; it bounces off a ceiling gap
    /// narrower than itself that a point would pass and goes through a wide one; it is as heavy as its source; a watched
    /// door that opens or shuts is seen at once, and the throw goes through it only open (broken, it stops nothing either). Returns
    /// the cost of one four-second throw among three hundred walls; throws on a failure.
    /// </summary>
    [Test]
    public static void Clear_KeepsNothingOfTheLevel_AndAThrowStillFlies()
    {
        var gravity = new Vector2(0f, -9.82f);
        var source = new PhysicsWorld(gravity);
        Wall(source, new Vector2(0f, -0.5f), 40f, 1f, Category.Cat1);
        Body grenade = source.CreateRectangle(0.18f, 0.28f, 30f, new Vector2(-30f, 30f), 0f, BodyType.Dynamic, Category.Cat5, Solid);
        var item = new ThrownItem(grenade, 30f, 5f, 0.28f, new Vector2(0f, 0.14f));
        var simulator = new ThrowSimulator(gravity);
        var (points, times, strikes) = (new Vector2[200], new float[200], new bool[200]);
        simulator.CopyWalls(source, Vector2.Zero, 20f, grenade);
        simulator.Simulate(item, new DryRoom(), new Vector2(0f, 1f), new Vector2(3f, 2f), 0f, 1f, 1f, 2, points, times, strikes);
        Check.True(simulator.WallCount > 0 && simulator.Thrown is not null, "walls copied and a body thrown");
        simulator.Clear();
        Check.True(simulator.WallCount == 0 && simulator.Thrown is null, "nothing of the level kept");
        ThrowResult free = simulator.Simulate(item, new DryRoom(), new Vector2(0f, 1f), new Vector2(3f, 2f), 0f, 1f, 1f, 2, points, times, strikes);
        Check.True(free.Count >= 2 && points[free.Count - 1].Y < 1f, "with no walls it falls freely");
    }

    [Test]
    public static void AGrenadesBox_BouncesRestsAndMeetsDoors_AsTheGameFliesIt()
    {
        FarseerPhysics.Settings.AllowSleep = true;
        FarseerPhysics.Settings.ContinuousPhysics = false;
        FarseerPhysics.Settings.VelocityIterations = 1;
        FarseerPhysics.Settings.PositionIterations = 1;
        var gravity = new Vector2(0f, -9.82f);
        var source = new PhysicsWorld(gravity);
        Wall(source, new Vector2(0f, -0.5f), 40f, 1f, Category.Cat1);
        Wall(source, new Vector2(6.5f, 3f), 1f, 8f, Category.Cat1);
        Wall(source, new Vector2(2.5f, 2f), 3f, 0.1f, Category.Cat3);
        Body grenade = source.CreateRectangle(0.18f, 0.28f, 30f, new Vector2(-30f, 30f), 0f, BodyType.Dynamic, Category.Cat5, Solid);
        grenade.Friction = 1f;
        grenade.Restitution = 0.05f;
        grenade.AngularDamping = 20f;
        grenade.LinearDamping = 0.1f;
        var item = new ThrownItem(grenade, 30f, 5f, 0.28f, new Vector2(0f, 0.14f));
        var dry = new DryRoom();
        var simulator = new ThrowSimulator(gravity);
        var points = new Vector2[400];
        var times = new float[400];
        var strikes = new bool[400];

        simulator.CopyWalls(source, Vector2.Zero, 20f, grenade);
        ThrowResult room = simulator.Simulate(item, dry, new Vector2(0f, 1f), new Vector2(6f, 3f), 0f, float.PositiveInfinity, 8f, 2, points, times, strikes);
        Vector2 rest = points[room.Count - 1];
        Require(room.End == ThrowEnd.Rest, $"comes to rest ({room.End})");
        Require(rest.X < 6f - 0.08f && rest.Y < 0.2f && rest.Y > 0.05f, $"on the floor before the wall ({rest})");
        Require(strikes.AsSpan(0, room.Count).Contains(true), "strikes the wall");
        Require(Math.Abs(simulator.Thrown!.Mass - grenade.Mass) < 1e-4f, "as heavy as its source");

        // A ceiling at 3 m whose end lies 0.05 m short of the throw's line, inside the box's half width (0.09): a point
        // would pass straight up, the box is caught by the corner (stopped, or pushed aside as the engine resolves the
        // smaller overlap). With the end 0.12 m away it passes untouched.
        float caught = Deflection(simulator, item, dry, 0.04f, points, times, strikes);
        Require(caught >= 0.03f, $"the corner of a ceiling inside the grenade's width catches it ({caught})");
        float clear = Deflection(simulator, item, dry, 0.12f, points, times, strikes);
        Require(clear < 0.01f, $"a ceiling beyond its width lets it pass ({clear})");

        // A door across the way, 3 m ahead, watched as the game's are: shut, it stops the throw; switched off (as the game
        // does once a door is fully open) the change is seen at once and, the walls copied again, the throw goes through;
        // a sensor (broken) it stops nothing either, so nothing to copy; switched back on (shut again) it is seen at once.
        var hall = new PhysicsWorld(gravity);
        Wall(hall, new Vector2(0f, -0.5f), 40f, 1f, Category.Cat1);
        Body door = hall.CreateRectangle(0.2f, 3f, 1.5f, new Vector2(3f, 1.5f), 0f, BodyType.Static, Category.Cat1, Category.All);
        float shut = Farthest(simulator, item, dry, hall, door, points, times, strikes);
        Require(shut < 3f, $"a shut door stops it ({shut})");
        door.Enabled = false;
        Require(simulator.DoorsChanged(), "a door opening is seen at once");
        float open = Farthest(simulator, item, dry, hall, door, points, times, strikes);
        Require(open > 3.5f, $"it goes through an open door ({open})");
        door.Enabled = true;
        door.SetIsSensor(true);
        Require(!simulator.DoorsChanged(), "a broken door stops nothing either");
        door.SetIsSensor(false);
        Require(simulator.DoorsChanged(), "a door shut again is seen at once");

        // Cost: three hundred walls about, a four-second throw.
        var crowd = new PhysicsWorld(gravity);
        for (int i = 0; i < 300; i++)
        {
            Wall(crowd, new Vector2(-30f + i % 20 * 3f, -1f + i / 20 * 3f), 1.2f, 0.3f, Category.Cat1);
        }
        Wall(crowd, new Vector2(0f, -3f), 80f, 1f, Category.Cat1);
        var clock = Stopwatch.StartNew();
        simulator.CopyWalls(crowd, Vector2.Zero, 30f, null);
        double copyMs = clock.Elapsed.TotalMilliseconds;
        clock.Restart();
        const int Runs = 20;
        for (int i = 0; i < Runs; i++)
        {
            simulator.Simulate(item, dry, new Vector2(0.5f, 0.5f), new Vector2(7f + i * 0.1f, 5f), -14f, 4.1f, 8f, 2, points, times, strikes);
        }
        double throwMs = clock.Elapsed.TotalMilliseconds / Runs;
        Console.WriteLine($"    {simulator.WallCount} walls copied in {copyMs:0.00} ms, a 4.1 s throw in {throwMs:0.00} ms");
        Check.True(throwMs < 8.0, $"a throw costs under half a frame's share ({throwMs:0.00} ms)");

        static void Require(bool condition, string what)
        {
            Check.True(condition, what);
        }
    }

    /// <summary>
    /// How far a grenade thrown straight up from (0, 1) is put off its line (or 1 if stopped below) by a ceiling at 3 m
    /// that starts <paramref name="edge"/> to its right.
    /// </summary>
    private static float Deflection(ThrowSimulator simulator, in ThrownItem item, IThrowSurroundings around, float edge,
        Vector2[] points, float[] times, bool[] strikes)
    {
        var world = new PhysicsWorld(new Vector2(0f, -9.82f));
        Wall(world, new Vector2(0f, -0.5f), 40f, 1f, Category.Cat1);
        Wall(world, new Vector2(edge + 10f, 3.05f), 20f, 0.1f, Category.Cat1);
        simulator.CopyWalls(world, Vector2.Zero, 20f, null);
        ThrowResult result = simulator.Simulate(item, around, new Vector2(0f, 1f), new Vector2(0f, 10f), 0f, 1.2f, 1.2f, 1, points, times, strikes);
        float off = 0f;
        bool above = false;
        for (int i = 0; i < result.Count; i++)
        {
            if (points[i].Y > 3.1f)
            {
                above = true;
                off = MathF.Max(off, MathF.Abs(points[i].X));
            }
        }
        return above ? off : 1f;
    }

    /// <summary>How far right a grenade thrown from (0, 1) gets among <paramref name="world"/>'s walls, copied afresh with <paramref name="door"/> watched.</summary>
    private static float Farthest(ThrowSimulator simulator, in ThrownItem item, IThrowSurroundings around, PhysicsWorld world, Body door,
        Vector2[] points, float[] times, bool[] strikes)
    {
        simulator.CopyWalls(world, Vector2.Zero, 20f, null);
        simulator.WatchDoor(door);
        if (simulator.DoorsChanged())
        {
            throw new InvalidOperationException("ThrowSimulator: a door just watched is not seen as changed");
        }
        ThrowResult result = simulator.Simulate(item, around, new Vector2(0f, 1f), new Vector2(8f, 2f), 0f, 3f, 3f, 2, points, times, strikes);
        float farthest = float.NegativeInfinity;
        for (int i = 0; i < result.Count; i++)
        {
            farthest = MathF.Max(farthest, points[i].X);
        }
        return farthest;
    }

    private static void Wall(PhysicsWorld world, Vector2 center, float width, float height, Category category)
    {
        Body wall = world.CreateRectangle(width, height, 1.5f, center, 0f, BodyType.Static, category, Category.All);
        wall.Friction = 0.5f;
    }

    /// <summary>One dry room everywhere.</summary>
    private sealed class DryRoom : IThrowSurroundings
    {
        public Place Locate(Vector2 position, out float waterLine)
        {
            waterLine = float.NegativeInfinity;
            return Place.Room;
        }
    }
}
