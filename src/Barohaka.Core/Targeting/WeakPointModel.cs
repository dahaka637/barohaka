using System.Numerics;
using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Targeting;

/// <summary>
/// One collidable part of a creature as a capsule (a segment swept by a radius), sim units, with the damage a round does
/// when it strikes this part first, relative to a plain hit (armor, weak spots and vitality already folded in).
/// <c>Id</c> is a stable identity chosen by the caller (the limb's index), so a choice survives between evaluations;
/// <c>Axis</c> is the unit direction of the capsule's segment (any unit vector when <c>HalfLength</c> is 0).
/// <c>Preference</c> weighs the part in the choice alone, on top of its damage: the head's
/// (<see cref="WeakPointSelector.HeadPreference"/>), so it is taken whenever it does nearly as much as the best part.
/// </summary>
public readonly record struct BodyPart(int Id, Vector2 Center, Vector2 Axis, float HalfLength, float Radius, float Multiplier, float Preference = 1f);

/// <summary>
/// Where shots aimed at one point land across the path, at the target's distance, sim units: the weapon's spread and the
/// round's, each uniform as the game draws them (a fixed pool of values evenly spread over ±½ the spread angle,
/// <c>Projectile.GetSpreadFromPool</c>), plus a normal error for what the prediction cannot know (the target's
/// manoeuvres and animation, the aim's own jitter).
/// </summary>
/// <param name="LauncherHalf">Half the width the weapon's spread covers there.</param>
/// <param name="RoundHalf">Half the width the round's own spread covers there.</param>
/// <param name="Sigma">Standard deviation of the normal error.</param>
public readonly record struct Scatter(float LauncherHalf, float RoundHalf, float Sigma)
{
    /// <summary>
    /// The scatter at <paramref name="distance"/> (sim units) of a weapon and a round spreading over the given full
    /// angles (radians), with the error of a prediction <paramref name="flightTime"/> seconds ahead of a target moving at
    /// <paramref name="targetSpeed"/> (sim/s): a floor for animation and noise, a little angular jitter, and a share of
    /// the target's travel while the round flies.
    /// </summary>
    public static Scatter At(float distance, float launcherSpread, float roundSpread, float flightTime, float targetSpeed)
    {
        distance = float.IsFinite(distance) ? MathF.Max(distance, 0f) : 0f;
        float sigma = 0.08f + 0.003f * distance + 0.1f * MathF.Max(flightTime, 0f) * MathF.Max(targetSpeed, 0f);
        return new Scatter(Half(launcherSpread), Half(roundSpread), float.IsFinite(sigma) ? sigma : 0.08f);

        float Half(float spread) => float.IsFinite(spread) ? distance * MathF.Tan(Math.Clamp(spread, 0f, 3f) / 2f) : 0f;
    }
}

/// <summary>
/// Where to aim on a body: the centre of part <see cref="Part"/> moved <see cref="Offset"/> sim units across the path
/// (along its left normal) and <see cref="Depth"/> along it, to where a round aimed there meets the body; the expected
/// damage multiplier of such a round, and the chance it strikes the body at all. <see cref="Glides"/>: the aim came here
/// from a point still in sight and a round aimed anywhere between strikes the body in sight, so it may ease across (see
/// <see cref="AimGlide"/>) instead of stepping.
/// </summary>
public readonly record struct AimChoice(int Part, float Offset, float Expected, float HitChance, float Depth = 0f, bool Glides = false);
