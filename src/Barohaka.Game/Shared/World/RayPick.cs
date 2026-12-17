using FarseerPhysics;
using FarseerPhysics.Collision;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using PhysicsWorld = FarseerPhysics.Dynamics.World;

namespace Barohaka.World;

/// <summary>
/// The nearest fixture a ray meets, found as the game's Submarine.PickBody finds it (a start inside a fixture when
/// allowed, else the nearest that counts along the ray), without the closures PickBody makes on every call: the aim
/// casts dozens of rays a tick. What counts is the caller's filter (RoundCast.Counts holds the game's own); the category
/// goes to the broad phase as PickBody passes it. One instance per caller, on the main thread. Allocation-free.
/// </summary>
internal sealed class RayPick
{
    private readonly Func<Fixture, Vector2, Vector2, float, float> onRay;
    private readonly Func<Fixture, bool> onStart;
    private Func<Fixture, bool> counts = static _ => true;
    private Vector2 start;
    private Fixture? nearest;

    public RayPick()
    {
        onRay = OnRay;
        onStart = OnStart;
    }

    /// <summary>The fraction of the ray to what was met, 1 when nothing.</summary>
    public float Fraction { get; private set; }

    /// <summary>Where the ray met it, or its end when nothing (the space the ray was cast in).</summary>
    public Vector2 Point { get; private set; }

    /// <summary>The body met first from <paramref name="a"/> to <paramref name="b"/>, or null.</summary>
    public Body? Nearest(PhysicsWorld world, Vector2 a, Vector2 b, Func<Fixture, bool> filter, Category category, bool allowInside)
    {
        (Fraction, Point, nearest) = (1f, b, null);
        if (Vector2.DistanceSquared(a, b) < 0.0001f)
        {
            return null; // as PickBody: too short to cast
        }
        (counts, start) = (filter, a);
        if (allowInside)
        {
            var box = new AABB(a - Vector2.One * 0.001f, a + Vector2.One * 0.001f);
            world.QueryAABB(onStart, ref box);
            if (nearest is not null)
            {
                (Fraction, Point) = (0f, a);
                return nearest.Body;
            }
        }
        world.RayCast(onRay, a, b, category);
        Point = a + (b - a) * Fraction;
        return nearest?.Body;
    }

    private bool OnStart(Fixture fixture)
    {
        if (!counts(fixture))
        {
            return true;
        }
        fixture.Body.GetTransform(out var transform);
        if (!fixture.Shape.TestPoint(ref transform, ref start))
        {
            return true;
        }
        nearest = fixture;
        return false;
    }

    private float OnRay(Fixture fixture, Vector2 point, Vector2 normal, float fraction)
    {
        if (!counts(fixture))
        {
            return -1f;
        }
        if (fraction < Fraction)
        {
            (Fraction, nearest) = (fraction, fixture);
        }
        return fraction;
    }
}
