using Barohaka.Client.Platform;
using Barohaka.Client.Platform.Bindings;
using Barohaka.Core.Ballistics;
using Barotrauma;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.Features.Grenades;

/// <summary>
/// The throwing arm after a tick, in the thrower's physics space: the shoulder joint, the hand and upper arm (whose
/// positions place the item as it leaves, Holdable.Drop), the torso's rotation, facing, the swing's angle and state, the
/// hand's spin; and the grip (the item's aim position: the arm's pose depends on it alone).
/// </summary>
internal readonly record struct ArmPose(Item Item, Point Grip, Vector2 Shoulder, Vector2 Hand, Vector2 UpperArm, float Torso, float Dir, float Swing, int State, float Spin, double Time);

/// <summary>
/// Where a throw leaves the hand. Until the player's own throws show it, the raised arm turned about its shoulder down to
/// the release angle with the item set past the hand; each throw of the player's own (the tick after a swing's last the
/// item has left the hand, placed by the arm as that tick left it) teaches the drop point, relative to the raised arm,
/// and the hand's spin, by grip.
/// </summary>
internal sealed class ThrowArm
{
    /// <summary>The throw's swing angle when the arm is raised, ready (Throwable).</summary>
    public const float Raised = MathF.PI / 2f;

    /// <summary>Throwable.ThrowState.Throwing: the swing is under way.</summary>
    public const int Swinging = 2;

    /// <summary>The swing's angle as the item leaves the hand, until seen (the tick the swing passes level, lagging a little).</summary>
    private const float ReleaseAngle = 0.15f;

    /// <summary>The hand's spin as it lets go, rad/s, facing right (the arm swings down), until seen.</summary>
    public const float ReleaseSpin = -12f;

    /// <summary>How much a new throw moves the learnt release; one seen this far (sim units) from where it was expected is not learnt from.</summary>
    private const float Learning = 0.5f, Implausible = 0.6f;

    private readonly Dictionary<Point, (Vector2 Release, float Spin)> learnt = [];

    /// <summary>The arm now, and at its last steady raise (the swing turns it from there).</summary>
    public ArmPose? Now { get; private set; }

    public ArmPose? RaisedArm { get; private set; }

    public void Reset()
    {
        Now = RaisedArm = null;
    }

    /// <summary>The hand's spin at the release for this grip, facing right.</summary>
    public float SpinFor(Point grip) => learnt.TryGetValue(grip, out var known) ? known.Spin : ReleaseSpin;

    /// <summary>Follows the arm this tick, and learns from a throw of the player's own as it leaves the hand.</summary>
    public void Update(Character? me, double now)
    {
        ArmPose? previous = Now;
        Now = me is null || me.IsDead ? null : Read(me, now);
        if (Now is { State: not Swinging } ready && ready.Swing >= Raised - 0.02f)
        {
            RaisedArm = ready;
        }
        if (me is null || previous is not { State: Swinging } swing || me.HeldItems.Contains(swing.Item) || swing.Item.Removed
            || ThrowBindings.ThrowerOf(swing.Item) != me)
        {
            return;
        }
        Vector2 drop = Xna(ThrowRelease.DropPoint(Num(swing.Hand), Num(swing.UpperArm)));
        if (RaisedArm is { } raised && raised.Item == swing.Item && raised.Dir == swing.Dir && raised.Grip == swing.Grip && now - raised.Time < 3.0)
        {
            float off = Vector2.Distance(ReleasePoint(raised, raised), drop);
            Vector2 seen = Xna(ThrowRelease.ToTorsoFrame(Num(drop - raised.Shoulder), raised.Torso, raised.Dir));
            if (off < Implausible)
            {
                float spin = swing.Spin * swing.Dir;
                learnt[swing.Grip] = learnt.TryGetValue(swing.Grip, out var old)
                    ? (Vector2.Lerp(old.Release, seen, Learning), MathHelper.Lerp(old.Spin, spin, Learning))
                    : (seen, spin);
            }
        }
    }

    /// <summary>
    /// Where the item will leave the hand, the arm raised and ready as in <paramref name="basis"/>, the body where
    /// <paramref name="body"/> has it.
    /// </summary>
    public Vector2 ReleasePoint(in ArmPose basis, in ArmPose body)
    {
        if (learnt.TryGetValue(basis.Grip, out var known))
        {
            return body.Shoulder + Xna(ThrowRelease.FromTorsoFrame(Num(known.Release), body.Torso, body.Dir));
        }
        float turn = ReleaseAngle - basis.Swing;
        Vector2 hand = body.Shoulder + Turned(basis.Hand - basis.Shoulder, basis, body, turn);
        Vector2 upper = body.Shoulder + Turned(basis.UpperArm - basis.Shoulder, basis, body, turn);
        return Xna(ThrowRelease.DropPoint(Num(hand), Num(upper)));
    }

    private static Vector2 Turned(Vector2 v, in ArmPose basis, in ArmPose body, float turn) =>
        Xna(ThrowRelease.FromTorsoFrame(Core.Mathematics.Angle.Rotate(ThrowRelease.ToTorsoFrame(Num(v), basis.Torso, basis.Dir), turn), body.Torso, body.Dir));

    /// <summary>The arm holding a throwable item now (the hand Holdable.Drop picks), or null.</summary>
    private static ArmPose? Read(Character me, double now)
    {

        foreach (Item item in me.HeldItems)
        {
            if (ThrowBindings.ThrowableOf(item) is not { } throwable)
            {
                continue;
            }
            bool left = me.Inventory.IsInLimbSlot(item, InvSlotType.LeftHand);
            AnimController body = me.AnimController;
            if (body.GetLimb(left ? LimbType.LeftHand : LimbType.RightHand) is not { } hand
                || body.GetLimb(left ? LimbType.LeftArm : LimbType.RightArm) is not { } upper
                || ThrowBindings.ShoulderOf(body, left) is not { } shoulder || ThrowBindings.SwingStateOf(throwable) is not { } state)
            {
                return null;
            }
            Limb torso = body.GetLimb(LimbType.Torso) ?? body.MainLimb;
            Vector2 grip = throwable.AimPos;
            return new ArmPose(item, new Point((int)MathF.Round(grip.X), (int)MathF.Round(grip.Y)), shoulder.WorldAnchorA, hand.SimPosition, upper.SimPosition,
                torso.Rotation, body.Dir, ThrowBindings.SwingOf(throwable) ?? Raised,
                state, hand.body.AngularVelocity, now);
        }
        return null;
    }

    private static NumVector2 Num(Vector2 v) => new(v.X, v.Y);

    private static Vector2 Xna(NumVector2 v) => new(v.X, v.Y);
}
