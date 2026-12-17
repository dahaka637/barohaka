using Barohaka.Core.Ballistics;
using FarseerPhysics;
using FarseerPhysics.Collision;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using PhysicsWorld = FarseerPhysics.Dynamics.World;

namespace Barohaka.Client.World.Throws;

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

    private readonly PhysicsWorld world;
    private readonly List<Body> walls = [];
    private readonly HashSet<Body> found = [];
    private readonly List<(Body Body, bool Blocks)> doors = [];
    private Body? thrown;

    public ThrowSimulator(Vector2 gravity) => world = new PhysicsWorld(gravity);

    /// <summary>Forgets the copied walls, the watched doors and the thrown body (a round's end: nothing of the level kept).</summary>
    public void Clear()
    {
        world.Clear();
        walls.Clear();
        doors.Clear();
        thrown = null;
    }

    /// <summary>How many walls and platforms are copied.</summary>
    public int WallCount => walls.Count;

    /// <summary>The last copy of a thrown item's body (for the game tests: as heavy as its source).</summary>
    internal Body? Thrown => thrown;

    /// <summary>
    /// Copies what a thrown item can meet within <paramref name="halfSize"/> of <paramref name="center"/> in
    /// <paramref name="source"/> (the game's world) as fixed bodies: shapes, friction, restitution, collision filters
    /// (open doors are sensors or off). Their positions are taken as they are now; nothing of the source is changed.
    /// </summary>
    public void CopyWalls(PhysicsWorld source, Vector2 center, float halfSize, Body? exclude)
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

        var output = new ThrowWriter(points, times, strikes);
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
}
