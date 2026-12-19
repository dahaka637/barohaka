using System.Numerics;
using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Ballistics;

/// <summary>The weapon end of an aiming problem, in world sim units, Y up.</summary>
/// <param name="Pivot">Point the barrel rotates around.</param>
/// <param name="MuzzleOffset">Spawn point of the round relative to the pivot, at angle 0; it rotates with the barrel.</param>
/// <param name="CarrierVelocity">Velocity of the submarine carrying the weapon, sim/s.</param>
/// <param name="Arc">Angles the barrel can reach.</param>
/// <param name="StrikesWithinReach">A held weapon: its round meets whatever lies between the pivot and the muzzle (the game
/// casts from the user's aim source to the muzzle before launching), so a target within the barrel's reach is shot at
/// point blank instead of being too close.</param>
public readonly record struct Launcher(Vector2 Pivot, Vector2 MuzzleOffset, Vector2 CarrierVelocity, AngleArc Arc, bool StrikesWithinReach = false)
{
    /// <summary>Where the round spawns when the barrel points at <paramref name="angle"/>.</summary>
    public Vector2 MuzzleAt(float angle) => Pivot + Angle.Rotate(MuzzleOffset, angle);

    /// <summary>
    /// Where a held weapon's round aimed at <paramref name="at"/> starts its flight (Projectile.Shoot): the barrel turned
    /// toward the point about the pivot, past any body between them; the pivot when a wall or door stands between it and
    /// the barrel (<paramref name="walled"/>) or the point is nearer than the barrel.
    /// </summary>
    public Vector2 LaunchToward(Vector2 at, bool walled)
    {
        Vector2 toward = at - Pivot;
        return walled || toward.LengthSquared() <= MuzzleOffset.LengthSquared() ? Pivot : MuzzleAt(MathF.Atan2(toward.Y, toward.X));
    }
}
