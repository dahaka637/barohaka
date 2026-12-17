using Barohaka.Core.Targeting;
using Barotrauma;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.World.Contacts;

/// <summary>Reads where a contact is and how it moves, every tick, for the contacts in use.</summary>
internal static class ContactReading
{
    /// <summary>Time constant of the weak part's offset smoothing, seconds (a swim stroke lasts about half a second).</summary>
    public const float WeakOffsetSmoothing = 0.15f;

    /// <summary>
    /// Reads the target's current aim point, velocity and bounds. Velocity (and so the estimated acceleration) is taken
    /// relative to <paramref name="frameVelocity"/>, the physics space the round flies in (zero for turrets).
    /// Returns false when the target is gone or dead.
    /// </summary>
    public static bool Refresh(Contact target, Vector2 origin, double now, Vector2 frameVelocity)
    {
        switch (target.Entity)
        {
            case Submarine sub when !sub.Removed && sub.PhysicsBody is not null:
            {
                Rectangle borders = sub.Borders;
                Vector2 min = sub.WorldPosition + new Vector2(borders.X, borders.Y - borders.Height);
                Vector2 max = min + new Vector2(borders.Width, borders.Height);
                Vector2 center = (min + max) / 2f;
                Vector2 velocity = sub.PhysicsBody.LinearVelocity;
                Set(target, center, velocity - frameVelocity, min, max, MathF.Min(borders.Width, borders.Height) / 200f, origin, now);
                return true;
            }
            // Down in the critical stage still reads (alive, its limbs where they are): whether it stays a target is the
            // scanner's rule (kept while the player fires at it, KeepWhileDown), not the reading's.
            case Character character when !character.Removed && !character.IsDead && character.Enabled:
            {
                Limb? main = character.AnimController.MainLimb;
                if (main is null || main.Removed)
                {
                    return false;
                }
                Vector2 min = new(float.MaxValue), max = new(float.MinValue);
                foreach (Limb limb in character.AnimController.Limbs)
                {
                    if (limb.IsSevered || limb.Removed)
                    {
                        continue;
                    }
                    Vector2 position = limb.WorldPosition;
                    float extent = limb.body?.GetMaxExtent() * 100f ?? 20f;
                    min = Vector2.Min(min, position - new Vector2(extent));
                    max = Vector2.Max(max, position + new Vector2(extent));
                }
                Vector2 carried = character.Submarine?.PhysicsBody?.LinearVelocity ?? Vector2.Zero;
                Vector2 velocity = main.LinearVelocity + carried;
                ReadBody(target, character, main, carried, frameVelocity, now);
                float radius = MathF.Max((max - min).Length() / 400f, ContactRules.MinHitRadius);
                // The weak part moves with the body: the body's position and velocity plus the part's offset, smoothed so the
                // swimming animation's wiggle does not shake the lead (the body's own motion is not delayed).
                Limb[] limbs = character.AnimController.Limbs;
                Vector2 aimPoint = main.WorldPosition;
                if (target.WeakLimb >= 0 && target.WeakLimb < limbs.Length && limbs[target.WeakLimb] is { Removed: false, IsSevered: false } weak)
                {
                    Vector2 offset = weak.WorldPosition + target.WeakShift - main.WorldPosition;
                    Vector2 was = target.WeakOffset;
                    float blend = target.WeakOffsetLimb == target.WeakLimb ? 1f - MathF.Exp(-(float)(now - target.WeakOffsetAt) / WeakOffsetSmoothing) : 1f;
                    target.WeakOffset += (offset - target.WeakOffset) * Math.Clamp(blend, 0f, 1f);
                    if (target.GlideNext)
                    {
                        // A hand weapon's move to a better point, the way there in sight: the point steps at once, the aim
                        // covers the step from where it was, riding with the body.
                        target.GlideNext = false;
                        Vector2 step = target.WeakOffset - was;
                        target.Glide.Begin(new NumVector2(step.X, step.Y), now);
                    }
                    target.WeakOffsetLimb = target.WeakLimb;
                    target.WeakOffsetAt = now;
                    NumVector2 left = target.Glide.Remaining(now);
                    aimPoint += target.WeakOffset - new Vector2(left.X, left.Y);
                }
                else
                {
                    target.WeakOffsetLimb = -1;
                    target.Glide.Stop();
                    target.GlideNext = false;
                }
                Set(target, aimPoint, velocity - frameVelocity, min, max, radius, origin, now);
                return true;
            }
            default:
                return false;
        }
    }

    /// <summary>
    /// The body's own reading: the main limb, the collider (what the creature's AI drives), and, latched, the body it clings
    /// to (the game's weld, LatchOntoAI.AttachJoints; the same physics space as the creature, so carried alike). On a
    /// multiplayer client the game drops the weld at the first hit and cannot remake it (LatchOntoAI's cooldown counts down
    /// only where the AI runs), so from then on a clinging creature reads free there and is led by its estimate.
    /// </summary>
    private static void ReadBody(Contact target, Character character, Limb main, Vector2 carried, Vector2 frameVelocity, double now)
    {
        Vector2 position = main.WorldPosition / 100f;
        Vector2 collider = (character.AnimController.Collider?.LinearVelocity ?? main.LinearVelocity) + carried;
        Body? holder = character.AIController is EnemyAIController { LatchOntoAI: { IsAttached: true } latch } ? latch.AttachJoints[0].BodyB : null;
        target.BodyPosition = new NumVector2(position.X, position.Y);
        target.BodyVelocity = Num(main.LinearVelocity + carried - frameVelocity);
        target.ColliderVelocity = Num(collider - frameVelocity);
        target.FrameVelocity = Num(frameVelocity);
        target.Latched = holder is not null;
        target.CarrierVelocity = holder is null ? NumVector2.Zero : Num(holder.LinearVelocity + carried - frameVelocity);
        target.Track.Observe(target.BodyPosition, Num(main.LinearVelocity + carried), now);
    }

    private static NumVector2 Num(Vector2 v) => new(v.X, v.Y);

    private static void Set(Contact target, Vector2 positionDisplay, Vector2 velocitySim, Vector2 min, Vector2 max, float radius, Vector2 origin, double now)
    {
        target.Position = new NumVector2(positionDisplay.X / 100f, positionDisplay.Y / 100f);
        target.Velocity = new NumVector2(velocitySim.X, velocitySim.Y);
        target.Motion.Observe(target.Velocity, now);
        target.BoundsMin = min;
        target.BoundsMax = max;
        target.HitRadius = radius;
        target.Distance = Vector2.Distance(positionDisplay, origin) / 100f;
    }
}
