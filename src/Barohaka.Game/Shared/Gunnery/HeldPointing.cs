using Barohaka.Core.Aim;
using Barohaka.World.Weapon;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Gunnery;

/// <summary>
/// Where to put a holder's cursor so its held weapon's next round leaves at a launch angle (docs/03-aim-model.md §8): the
/// game turns the weapon toward the cursor's direction from the aim source plus its own turn, easing after the physics
/// step. The player's lock and the bots' aim point their weapons through this.
/// </summary>
internal static class HeldPointing
{
    /// <summary>The cursor's distance from the aim source, display units: far, so the source's small moves leave its direction.</summary>
    public const float CursorDistance = 3000f;

    /// <summary>How far from the aim source the server rebuilds a player's cursor along the angle sent, display units.</summary>
    public const float ServerCursorDistance = 500f;

    /// <summary>
    /// The cursor (world display units) that points <paramref name="item"/>, held by <paramref name="holder"/>, along
    /// <paramref name="launchAngle"/>; null when the weapon is gone (removed between the update and the cursor's use).
    /// <paramref name="sentToServer"/>: a multiplayer client's player, whose server rebuilds the cursor along the angle sent
    /// from where the aim source was before its step. <paramref name="overdrive"/>: the cursor is set where the weapon eases
    /// in the same tick (the player's), so it is driven past the angle to arrive there in one step; a bot's cursor reaches
    /// the weapon a tick later, where driving past it would ring, so it points straight at the angle.
    /// </summary>
    public static Vector2? Cursor(Character holder, Item item, float launchAngle, bool sentToServer, bool overdrive)
    {
        if (item.Removed || item.body is not { } body)
        {
            return null;
        }
        AnimController anim = holder.AnimController;
        float turn = HeldWeaponReading.AimTurnOf(holder, item);
        int facing = anim.Dir < 0f ? -1 : 1;
        bool keepFacing = HeldAim.KeepsFacing(launchAngle - turn, facing);
        float flip = body.Dir < 0f ? MathF.PI : 0f;
        float rotation = keepFacing && overdrive ? HeldAim.Target(body.Rotation, launchAngle + flip, HeldAim.Gain((float)Timing.Step)) - flip : launchAngle;
        float angle = rotation - turn;
        Vector2 step = anim.Collider.LinearVelocity * ((float)Timing.Step * 100f);
        Vector2 source = anim.AimSourceWorldPos + step;
        if (sentToServer)
        {
            angle = HeldAim.AngleToSend(angle, new System.Numerics.Vector2(step.X, step.Y), ServerCursorDistance);
        }
        float sourceOffset = anim.AimSourcePos.X + step.X - anim.Collider.Position.X;
        float distance = HeldAim.CursorReach(angle, facing, keepFacing, sourceOffset, CursorDistance);
        return source + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * distance;
    }
}
