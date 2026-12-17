using Barohaka.World;
using Barotrauma;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;

namespace Barohaka.World;

/// <summary>
/// What a round flying straight meets, across the game's physics spaces. The game keeps each submarine's inside in a
/// physics space of its own, where its walls stand section by section (a destroyed section has no body), and rounds meet
/// them there; its outer body in the world's space is no wall in itself: a round touching it strikes the wall standing
/// there, or flies on through the breach (Projectile.ShouldIgnoreSubmarineCollision), except the fittings of another
/// submarine's hull (an item's outer fixture), which stop it. So the world's space is cast for terrain, those in open water
/// and such fittings, and every submarine the stretch passes is cast in its own space for its walls, doors and those
/// aboard; the nearest of all is met. The filters are made once and read the cast under way from fields: no garbage.
/// </summary>
internal sealed class RoundCast(WorldFrame frame)
{
    /// <summary>What a round meets: walls and doors, the living and the dead, terrain.</summary>
    public const Category RoundMeets = Physics.CollisionLevel | Physics.CollisionWall | Physics.CollisionCharacter;

    /// <summary>A submarine is looked into when a stretch passes this near its borders, sim units.</summary>
    private const float NearSubmarine = 2f;

    private readonly RayPick pick = new();
    private Predicate<Fixture> meets = static _ => true, pickingAlso = static _ => true;
    private Submarine? launcher, inside;
    private Predicate<Fixture>? inWorld, inSubmarine;
    private Func<Fixture, bool>? gameFilter;
    private Category picking;

    /// <summary>
    /// The game's Submarine.PickBody (its filter, <see cref="Counts"/>, and the <paramref name="also"/> it is given) without
    /// the closures it makes on every call: the body met first in the game's physics, or null; then <see cref="LastFraction"/>
    /// and <see cref="LastPoint"/>.
    /// </summary>
    public Body? Pick(Vector2 a, Vector2 b, Category category, Predicate<Fixture> also, bool allowInside = false)
    {
        (picking, pickingAlso) = (category, also);
        gameFilter ??= fixture => Counts(fixture, picking) && pickingAlso(fixture);
        return pick.Nearest(GameMain.World, a, b, gameFilter, category, allowInside);
    }

    /// <summary>The last pick's fraction of its ray, 1 when nothing was met.</summary>
    public float LastFraction => pick.Fraction;

    /// <summary>Where the last pick met something, or its ray's end.</summary>
    public Vector2 LastPoint => pick.Point;

    /// <summary>
    /// The game's own test of a fixture a pick meets (Submarine.CheckFixtureCollision with sensors ignored and no ignored
    /// bodies): a solid that collides, of the category asked for, a platform only when platforms are asked for.
    /// </summary>
    public static bool Counts(Fixture? fixture, Category category) => fixture is not null && !fixture.IsSensor
        && fixture.CollisionCategories != Category.None && fixture.CollisionCategories != Category.Cat5
        && (fixture.CollisionCategories.HasFlag(category) || category.HasFlag(fixture.CollisionCategories))
        && !(fixture.Body.UserData is Structure { IsPlatform: not false } && !category.HasFlag(Physics.CollisionPlatform));

    /// <summary>
    /// What a round from <paramref name="a"/> to <paramref name="b"/> (world physics space) meets first, where
    /// (<paramref name="at"/>, world space) and at what fraction (<paramref name="fraction"/>; the largest float when nothing).
    /// </summary>
    /// <param name="what">What the caller lets a round meet, in any space.</param>
    /// <param name="shooterSub">The shooter's submarine: its outer body is not met from inside it.</param>
    /// <param name="skip">A submarine not looked into: the caller meets it its own way (a turret's own walls).</param>
    /// <param name="skipToo">Another such submarine.</param>
    /// <param name="allowInside">A start inside something meets it (a muzzle pressed into a wall).</param>
    public Body? Cast(Vector2 a, Vector2 b, Predicate<Fixture> what, Submarine? shooterSub, Submarine? skip, Submarine? skipToo,
        bool allowInside, out Vector2 at, out float fraction)
    {
        meets = what;
        launcher = shooterSub;
        inWorld ??= fixture => meets(fixture) && fixture.Body.UserData is not Gap && (fixture.Body.UserData is not Submarine sub
            || sub != launcher && fixture.UserData is Item && fixture.CollidesWith != Category.None);
        inSubmarine ??= fixture => meets(fixture) && inside is { } sub && Inside(fixture.Body.UserData, sub);

        Body? met = Pick(a, b, RoundMeets, inWorld, allowInside);
        fraction = met is null ? float.MaxValue : Math.Clamp(LastFraction, 0f, 1f);
        at = LastPoint;
        float left = MathF.Min(a.X, b.X) - NearSubmarine, right = MathF.Max(a.X, b.X) + NearSubmarine;
        float bottom = MathF.Min(a.Y, b.Y) - NearSubmarine, top = MathF.Max(a.Y, b.Y) + NearSubmarine;
        foreach (Submarine sub in frame.Submarines)
        {
            // Borders: around the submarine's centre, Y their top (up is +Y), display units.
            Rectangle borders = sub.Borders;
            if (sub == skip || sub == skipToo || sub.Removed || borders.Width <= 0)
            {
                continue;
            }
            float subLeft = (sub.WorldPosition.X + borders.X) / 100f, subTop = (sub.WorldPosition.Y + borders.Y) / 100f;
            if (right < subLeft || left > subLeft + borders.Width / 100f || bottom > subTop || top < subTop - borders.Height / 100f)
            {
                continue;
            }
            inside = sub;
            Vector2 offset = sub.SimPosition;
            Body? there = Pick(a - offset, b - offset, RoundMeets, inSubmarine, allowInside);
            if (there is not null && LastFraction < fraction)
            {
                met = there;
                fraction = Math.Clamp(LastFraction, 0f, 1f);
                at = LastPoint + offset;
            }
        }
        inside = null;
        return met;
    }

    /// <summary>
    /// True when a body met in <paramref name="sub"/>'s own physics space stops a round there, as the game's ray in a
    /// submarine's space has it (Projectile.DoRayCast): not what belongs to another submarine, nor a gap's or a room's.
    /// </summary>
    private static bool Inside(object? userData, Submarine sub) => userData switch
    {
        Gap or Hull => false,
        Entity entity => entity.Submarine == sub,
        Limb limb => limb.character?.Submarine == sub,
        _ => true,
    };

    /// <summary>The character a physics body belongs to (a limb or the collider), or null.</summary>
    public static Character? OwnerOf(object? userData) => userData switch
    {
        Limb limb => limb.character,
        Character character => character,
        _ => null,
    };

    /// <summary>
    /// A character's collider, which rounds pass through: they strike its limbs, unless its ragdoll is simplified far from
    /// the camera (Projectile.ShouldIgnoreCharacterFixture). Counting the wider collider would call a shot beside someone a hit.
    /// </summary>
    public static bool IgnoredByRounds(object? userData) => userData is Character { AnimController.SimplePhysicsEnabled: false };

    /// <summary>The submarine a struck body belongs to (its hull, a wall, an item of it), or null.</summary>
    public static Submarine? SubmarineOf(object? userData) => userData switch
    {
        Submarine hull => hull,
        Structure { Submarine: { } wallOf } => wallOf,
        Item { Submarine: { } itemOf } => itemOf,
        _ => null,
    };
}
