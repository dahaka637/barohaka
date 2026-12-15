using System.Diagnostics;
using Barohaka.Core.Ballistics;
using FarseerPhysics;
using FarseerPhysics.Collision;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;

namespace Barohaka.Combat;

/// <summary>Why a predicted throw ends.</summary>
internal enum ThrowEnd : byte
{
    /// <summary>The fuse burnt out: the item bursts at the last point.</summary>
    Fuse,

    /// <summary>The item came to rest at the last point (a fused one bursts there later).</summary>
    Rest,

    /// <summary>The item left the thrower's submarine (out through a breach or hatch, or into another): not followed further.</summary>
    Away,

    /// <summary>The prediction's time or buffer ran out first.</summary>
    Horizon,
}

/// <summary>A predicted throw: the points written, why and when it ends (seconds after the release).</summary>
internal readonly record struct ThrowResult(int Count, ThrowEnd End, float Seconds);

/// <summary>Where a thrown item is, for the water and for which space it flies in.</summary>
internal enum Place : byte
{
    /// <summary>Inside a room of the thrower's submarine.</summary>
    Room,

    /// <summary>
    /// Out of every room: in the open water, or for a moment between two rooms (a doorway's depth), which the game also
    /// counts as water (full drag and buoyancy, no splash).
    /// </summary>
    Water,

    /// <summary>Out of the thrower's space (past its submarine's borders, or into another's room): not followed further.</summary>
    Away,
}

/// <summary>The rooms around a throw, in the thrower's physics space (sim units).</summary>
internal interface IThrowSurroundings
{
    /// <summary>Where a point is; in a room, also the room's water line (its floor when dry).</summary>
    Place Locate(Vector2 position, out float waterLine);
}

/// <summary>The thrown item: its body (copied, never touched) and what the game adds to it each tick in the water.</summary>
/// <param name="Body">The item's own physics body.</param>
/// <param name="Density">The body's density (<c>PhysicsBody.Density</c>): buoyancy and drag scale with mass over it.</param>
/// <param name="WaterDrag">The item's own water drag coefficient, once it has landed (in flight it is the throw's).</param>
/// <param name="Height">The item's height, sim units: how deep it must sink to be all under water.</param>
/// <param name="LocalFront">Its body's front (<c>PhysicsBody.GetLocalFront</c>), where the water drag acts.</param>
internal readonly record struct ThrownItem(Body Body, float Density, float WaterDrag, float Height, Vector2 LocalFront);

/// <summary>
/// A throw flown by the game's own physics engine: a private Farseer world holding copies of the walls, doors, platforms
/// and terrain around the throw (as they stand now) and a copy of the thrown item's own body (its real shape, a box for
/// grenades, so it meets corners and narrow gaps as the item will), stepped as the game steps its world: 1/60 s, with the
/// solver settings the game sets for every world (Farseer's are global). Each tick adds what the game adds to a thrown
/// item (<c>Throwable.Update</c>, <c>Item.Update</c>): water drag at its front and buoyancy, a splash's slowdown, the
/// speed limit, and the landing (once slow it lands on platforms too and takes its own water drag back).
/// </summary>
internal sealed class ThrowSimulator
{
    private const float Tick = 1f / 60f;

    /// <summary>What a thrown item can ever meet: walls and doors, platforms, terrain.</summary>
    private const Category Solid = Category.Cat1 | Category.Cat3 | Category.Cat8;

    /// <summary>In flight a thrown item meets walls, doors and terrain only (<c>Throwable</c>).</summary>
    private const Category InFlight = Category.Cat1 | Category.Cat8;

    /// <summary>Once slow it lands on platforms as well (<c>Throwable</c>).</summary>
    private const Category Landed = Solid;

    /// <summary>A change of velocity in one tick beyond gravity's, m/s, that marks a strike.</summary>
    private const float StrikeSpeed = 0.6f;

    private readonly World world;
    private readonly List<Body> walls = [];
    private readonly HashSet<Body> found = [];
    private readonly List<(Body Body, bool Blocks)> doors = [];
    private Body? thrown;

    public ThrowSimulator(Vector2 gravity) => world = new World(gravity);

    /// <summary>How many walls and platforms are copied.</summary>
    public int WallCount => walls.Count;

    /// <summary>
    /// Copies what a thrown item can meet within <paramref name="halfSize"/> of <paramref name="center"/> in
    /// <paramref name="source"/> (the game's world) as fixed bodies: shapes, friction, restitution, collision filters
    /// (open doors are sensors or off). Their positions are taken as they are now; nothing of the source is changed.
    /// </summary>
    public void CopyWalls(World source, Vector2 center, float halfSize, Body? exclude)
    {
        thrown = null;
        world.Clear();
        walls.Clear();
        found.Clear();
        doors.Clear();
        var box = new AABB(center - new Vector2(halfSize), center + new Vector2(halfSize));
        source.QueryAABB(fixture =>
        {
            if (fixture.Body != exclude && (fixture.CollisionCategories & Solid) != 0)
            {
                found.Add(fixture.Body);
            }
            return true;
        }, ref box);
        foreach (Body body in found)
        {
            Body copy = world.CreateBody(body.Position, body.Rotation, BodyType.Static, findNewContacts: false);
            foreach (Fixture fixture in body.FixtureList)
            {
                if ((fixture.CollisionCategories & Solid) != 0)
                {
                    fixture.CloneOnto(copy);
                }
            }
            walls.Add(copy);
        }
        found.Clear();
    }

    /// <summary>
    /// Watches a door's body, of the game's world, as it stands now: the game switches it off once the door is fully open
    /// and on again once fully shut, and makes it a sensor while the door is broken. <see cref="DoorsChanged"/> tells when
    /// one no longer stands so, for the walls to be copied again; <see cref="CopyWalls"/> forgets them.
    /// </summary>
    public void WatchDoor(Body body) => doors.Add((body, Blocks(body)));

    /// <summary>Whether a watched door opened, shut, broke, was mended or was removed since it was watched.</summary>
    public bool DoorsChanged()
    {
        foreach ((Body body, bool blocks) in doors)
        {
            if (Blocks(body) != blocks)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a body stops a thrown item: in its world, switched on, not a sensor (the game flags all its fixtures alike).</summary>
    private static bool Blocks(Body body) => body.World is not null && body.Enabled && body.FixtureList.Count > 0 && !body.FixtureList[0].IsSensor;

    /// <summary>Simulates a throw from its release.</summary>
    /// <param name="item">The thrown item.</param>
    /// <param name="around">Its rooms, for the water and for leaving the space.</param>
    /// <param name="start">Release point (<see cref="ThrowRelease.DropPoint"/>); the body is upright there (<c>Holdable.Drop</c>).</param>
    /// <param name="velocity">Release velocity (<see cref="ThrowRelease.LaunchVelocity"/>).</param>
    /// <param name="spin">Release angular velocity: the throwing hand's.</param>
    /// <param name="fuseSeconds">Seconds from the release to the burst; infinity without a fuse.</param>
    /// <param name="horizonSeconds">Longest flight simulated.</param>
    /// <param name="ticksPerPoint">Game ticks between points; strikes and the end are always written.</param>
    /// <param name="points">Output points, in the thrower's physics space.</param>
    /// <param name="times">Seconds after the release of each point (same length as <paramref name="points"/>).</param>
    /// <param name="strikes">True where the item struck something (same length as <paramref name="points"/>).</param>
    public ThrowResult Simulate(in ThrownItem item, IThrowSurroundings around, Vector2 start, Vector2 velocity, float spin,
        float fuseSeconds, float horizonSeconds, int ticksPerPoint, Span<Vector2> points, Span<float> times, Span<bool> strikes)
    {
        if (points.Length < 2 || times.Length < points.Length || strikes.Length < points.Length || ticksPerPoint < 1
            || !float.IsFinite(start.X) || !float.IsFinite(start.Y) || !float.IsFinite(velocity.X) || !float.IsFinite(velocity.Y))
        {
            return new ThrowResult(0, ThrowEnd.Horizon, 0f);
        }
        Body body = Spawn(item.Body, start);
        body.LinearVelocity = velocity;
        body.AngularVelocity = float.IsFinite(spin) ? spin : 0f;

        var output = new Writer(points, times, strikes);
        output.Add(start, 0f, false);
        float last = MathF.Min(fuseSeconds, horizonSeconds);
        int lastTick = float.IsFinite(last) ? (int)MathF.Ceiling(MathF.Max(last, 0f) / Tick) : 0;
        bool midAir = true, bullet = true;
        float drag = GamePhysics.ThrownWaterDragCoefficient;
        Place place = around.Locate(start, out float waterLine);
        bool inWater = place != Place.Room || start.Y < waterLine;
        Vector2 gravity = world.Gravity * body.GravityScale * (body.IgnoreGravity ? 0f : 1f);
        for (int tick = 1; tick <= lastTick; tick++)
        {
            float time = tick * Tick;
            Vector2 velocityNow = body.LinearVelocity;

            // Throwable.Update, from the tick after the release: no longer a bullet, then landed once slow.
            if (tick > 1 && midAir)
            {
                if (bullet && velocityNow.LengthSquared() < GamePhysics.BulletSpeedSquared)
                {
                    bullet = false;
                }
                if (velocityNow.LengthSquared() < GamePhysics.RestSpeedSquared)
                {
                    midAir = false;
                    body.CollidesWith = Landed;
                    drag = item.WaterDrag;
                }
            }

            // Item.Update: the room it is in (and the space), the speed limit, the water, a splash.
            if (MathF.Abs(velocityNow.X) > 0.01f || MathF.Abs(velocityNow.Y) > 0.01f)
            {
                place = around.Locate(body.Position, out waterLine);
                if (place == Place.Away)
                {
                    output.Add(body.Position, time, false);
                    return new ThrowResult(output.Count, ThrowEnd.Away, time);
                }
                Vector2 limited = body.LinearVelocity;
                body.LinearVelocity = new Vector2(MathHelper.Clamp(limited.X, -GamePhysics.MaxThrowSpeed, GamePhysics.MaxThrowSpeed),
                    MathHelper.Clamp(limited.Y, -GamePhysics.MaxThrowSpeed, GamePhysics.MaxThrowSpeed));
            }
            if (inWater)
            {
                WaterForces(body, item, place, waterLine, drag, bullet);
            }
            bool wasInWater = inWater;
            inWater = place != Place.Room || body.Position.Y < waterLine;
            if (inWater && !wasInWater && place == Place.Room && body.LinearVelocity.Y < -1f)
            {
                body.LinearVelocity *= 0.2f;
            }

            Vector2 before = body.LinearVelocity;
            world.Step(Tick);
            Vector2 at = body.Position;
            if (!float.IsFinite(at.X) || !float.IsFinite(at.Y))
            {
                return new ThrowResult(output.Count, ThrowEnd.Horizon, time);
            }
            bool struck = (body.LinearVelocity - before - gravity * Tick).Length() > StrikeSpeed;

            if (time >= fuseSeconds)
            {
                output.Add(at, time, struck);
                return new ThrowResult(output.Count, ThrowEnd.Fuse, time);
            }
            // Asleep, as the game's own body would fall asleep (the same rules): it lies there until it bursts.
            if (!midAir && !body.Awake)
            {
                output.Add(at, time, struck);
                return new ThrowResult(output.Count, ThrowEnd.Rest, time);
            }
            if (struck || tick % ticksPerPoint == 0)
            {
                output.Add(at, time, struck);
                if (output.Full)
                {
                    return new ThrowResult(output.Count, ThrowEnd.Horizon, time);
                }
            }
        }
        float end = lastTick * Tick;
        if (output.Count < 2 || output.Last != body.Position)
        {
            output.Add(body.Position, end, false);
        }
        return new ThrowResult(output.Count, ThrowEnd.Horizon, end);
    }

    /// <summary>Writes the points, their times and strike marks without passing the buffers' end.</summary>
    private ref struct Writer(Span<Vector2> points, Span<float> times, Span<bool> strikes)
    {
        private readonly Span<Vector2> points = points;
        private readonly Span<float> times = times;
        private readonly Span<bool> strikes = strikes;

        public int Count { get; private set; }

        public readonly bool Full => Count >= points.Length;

        public readonly Vector2 Last => points[Count - 1];

        public void Add(Vector2 point, float time, bool strike)
        {
            if (Full)
            {
                return;
            }
            points[Count] = point;
            times[Count] = time;
            strikes[Count] = strike;
            Count++;
        }
    }

    /// <summary>A fresh copy of the item's body at the release point, upright (the previous one is removed).</summary>
    private Body Spawn(Body source, Vector2 start)
    {
        if (thrown is not null && thrown.World == world)
        {
            world.Remove(thrown);
        }
        Body body = world.CreateBody(start, 0f, BodyType.Dynamic, findNewContacts: false);
        foreach (Fixture fixture in source.FixtureList)
        {
            fixture.CloneOnto(body);
        }
        body.LinearDamping = source.LinearDamping;
        body.AngularDamping = source.AngularDamping;
        body.GravityScale = source.GravityScale;
        body.IgnoreGravity = source.IgnoreGravity;
        body.FixedRotation = source.FixedRotation;
        body.CollidesWith = InFlight;
        thrown = body;
        return body;
    }

    /// <summary>
    /// <c>Item.ApplyWaterForces</c>: drag against the speed of the body's front, applied just behind it (it turns the item
    /// to trail its front), a tenth of it while the item flies as a bullet; buoyancy for the share under water; a little
    /// spin damping.
    /// </summary>
    private static void WaterForces(Body body, in ThrownItem item, Place place, float waterLine, float drag, bool bullet)
    {
        if (body.Mass <= 0f || item.Density <= 0f)
        {
            return;
        }
        float submerged = 1f;
        if (place == Place.Room)
        {
            submerged = MathF.Min((waterLine - body.Position.Y) / MathF.Max(item.Height, 1e-3f), 1f);
            if (submerged <= 0f)
            {
                return;
            }
        }
        bool moving = body.LinearVelocity.LengthSquared() > 0.001f;
        float volume = body.Mass / item.Density;
        if (moving)
        {
            Vector2 front = body.GetLinearVelocityFromLocalPoint(item.LocalFront);
            float speed = front.Length();
            if (speed > 0f)
            {
                float force = speed * speed * drag * volume * 10f * (bullet ? 0.1f : 1f);
                body.ApplyForce(-front / speed * force, body.GetWorldPoint(-item.LocalFront * 0.01f));
            }
        }
        if (moving || item.Density <= 10f)
        {
            body.ApplyForce(-body.World.Gravity * body.GravityScale * submerged * volume * 10f);
        }
        if (MathF.Abs(body.AngularVelocity) > 0.0001f)
        {
            body.ApplyTorque(body.AngularVelocity * volume * -0.1f);
        }
    }

    /// <summary>
    /// For the game tests: the engine with the game's settings, a grenade's box thrown in a small room. It flies over a
    /// platform (in flight it ignores them), strikes the far wall and rests on the floor; it bounces off a ceiling gap
    /// narrower than itself that a point would pass and goes through a wide one; it is as heavy as its source; a watched
    /// door that opens or shuts is seen at once, and the throw goes through it only open (broken, it stops nothing either). Returns
    /// the cost of one four-second throw among three hundred walls; throws on a failure.
    /// </summary>
    public static string SelfTest()
    {
        FarseerPhysics.Settings.AllowSleep = true;
        FarseerPhysics.Settings.ContinuousPhysics = false;
        FarseerPhysics.Settings.VelocityIterations = 1;
        FarseerPhysics.Settings.PositionIterations = 1;
        var gravity = new Vector2(0f, -9.82f);
        var source = new World(gravity);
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
        Require(Math.Abs(simulator.thrown!.Mass - grenade.Mass) < 1e-4f, "as heavy as its source");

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
        var hall = new World(gravity);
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
        var crowd = new World(gravity);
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
        return $"{simulator.WallCount} walls copied in {copyMs:0.00} ms, a 4.1 s throw in {throwMs:0.00} ms";

        static void Require(bool condition, string what)
        {
            if (!condition)
            {
                throw new InvalidOperationException("ThrowSimulator: " + what);
            }
        }
    }

    /// <summary>
    /// How far a grenade thrown straight up from (0, 1) is put off its line (or 1 if stopped below) by a ceiling at 3 m
    /// that starts <paramref name="edge"/> to its right.
    /// </summary>
    private static float Deflection(ThrowSimulator simulator, in ThrownItem item, IThrowSurroundings around, float edge,
        Vector2[] points, float[] times, bool[] strikes)
    {
        var world = new World(new Vector2(0f, -9.82f));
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
    private static float Farthest(ThrowSimulator simulator, in ThrownItem item, IThrowSurroundings around, World world, Body door,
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

    private static void Wall(World world, Vector2 center, float width, float height, Category category)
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
