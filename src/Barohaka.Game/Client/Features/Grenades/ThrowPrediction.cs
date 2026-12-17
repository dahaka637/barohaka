using Barohaka.Client.Platform;
using Barohaka.Client.Platform.Bindings;
using Barohaka.Client.Presentation;
using Barohaka.Client.World;
using Barohaka.Client.World.Throws;
using Barohaka.Core.Ballistics;
using Barohaka.Core.Layout;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.Features.Grenades;

/// <summary>
/// While the player aims a throwable item, its throw as the game will fly it: released where the game releases it
/// (<see cref="ThrowArm"/>), in the direction the game running the throw takes (a server rebuilds a remote player's
/// cursor from the aim's angle alone), then flown by the game's own physics engine with the item's real body among
/// copies of the walls around (<see cref="ThrowSimulator"/>): it tumbles, strikes corners, bounces, slides, drops through
/// holes, is slowed by water, until its fuse burns out or it rests. Marks every half second show its pace, rings where it
/// strikes; at the end the burst (red when it would take the player) and its time. Flown again whenever what it starts
/// from changes, within a share of the game's time; the private world is emptied at every round.
/// </summary>
internal sealed class ThrowPrediction
{
    private const int Kind = 22;

    /// <summary>Seconds from the throw's click to the release: the raised arm swings down to level at 15 rad/s (Throwable.Update).</summary>
    private const float ReleaseDelay = MathF.PI / 2f / 15f;

    /// <summary>The walls copied reach as far as the throw can go, within these bounds (sim units), copied again this often.</summary>
    private const float MinWallReach = 8f, MaxWallReach = 30f, DoorReach = 3f;
    private const double WallSeconds = 1.5;

    /// <summary>The share of the game's time the prediction may take.</summary>
    private const double FlightBudget = 0.12;

    private const float Horizon = 8f, PaceMark = 0.5f;
    private const int TicksPerPoint = 2, MaxPoints = 320;

    private readonly ThrowArm arm = new();
    private readonly ThrowSimulator simulator = new(new Vector2(0f, -9.82f));
    private readonly HullSurroundings surroundings = new();
    private readonly Vector2[] points = new Vector2[MaxPoints];
    private readonly float[] times = new float[MaxPoints];
    private readonly bool[] strikes = new bool[MaxPoints];
    private ThrowResult result;
    private bool shown;
    private float fuse, reach;
    private Submarine? frame, wallFrame;
    private Vector2 wallCenter, flownStart, flownVelocity;
    private float wallReach, flownSpin, flownFuse;
    private double wallsAt = double.NegativeInfinity, flownAt = double.NegativeInfinity, flightCost;

    /// <summary>A new round, the vision off: nothing of the last throw or its walls kept.</summary>
    public void Reset()
    {
        if (!shown && arm.Now is null && simulator.WallCount == 0 && simulator.Thrown is null)
        {
            return; // nothing held: called every tick while the vision is off
        }
        arm.Reset();
        simulator.Clear();
        surroundings.Reset(null);
        shown = false;
        (wallFrame, frame) = (null, null);
        wallsAt = double.NegativeInfinity;
    }

    public void Update(Character? me, Explosives explosives, double now)
    {
        arm.Update(me, now);
        bool wasShown = shown;
        shown = false;
        if (me is null || me.IsDead || me.IsIncapacitated || !me.IsKeyDown(InputType.Aim) || arm.Now is not { } pose
            || pose.Item.body?.FarseerBody is not { } source || ThrowBindings.ThrowableOf(pose.Item) is not { } throwable)
        {
            return;
        }
        Item held = pose.Item;
        // The arm raised and ready, which the swing turns down; during the swing, where it started.
        ArmPose basis = arm.RaisedArm is { } raised && raised.Item == held && raised.Dir == pose.Dir ? raised : pose;
        Vector2 start = arm.ReleasePoint(basis, pose.State == ThrowArm.Swinging ? basis : pose);
        Vector2 origin = me.Submarine?.Position ?? Vector2.Zero;
        NumVector2 direction = ThrowRelease.Direction(Num(me.Position), Num(me.AimRefPosition), Num(me.CursorWorldPosition - origin),
            remote: GameMain.NetworkMember is { IsClient: true });
        if (direction == NumVector2.Zero)
        {
            return;
        }
        float force = ThrowBindings.ForceOf(throwable);
        NumVector2 velocity = ThrowRelease.LaunchVelocity(direction, force);
        (fuse, reach) = (float.PositiveInfinity, 0f);
        if (explosives.FuseOf(held.Prefab) is { } heldFuse)
        {
            fuse = Explosives.Remaining(held, heldFuse) is { } burning ? MathF.Max(burning - ReleaseDelay, 0f) : MathF.Max(held.Condition, 0f) / heldFuse.Rate;
            reach = Explosives.Reach(held, heldFuse, me);
        }
        var launch = new Vector2(velocity.X, velocity.Y);
        float spin = arm.SpinFor(pose.Grip) * pose.Dir;
        float speed = MathF.Min(force * GamePhysics.ThrowImpulseFactor, GamePhysics.MaxThrowSpeed);
        float wallsReach = Math.Clamp(speed * speed / 9.82f * 1.5f + 3f, MinWallReach, MaxWallReach);
        bool walls = wallFrame != me.Submarine || now - wallsAt >= WallSeconds || Vector2.DistanceSquared(wallCenter, start) > 25f
            || MathF.Abs(wallsReach - wallReach) > 1f || simulator.DoorsChanged();
        // Within 1 cm and 0.03 m/s of the last flight the arc would not change visibly (the arm sways all the time).
        bool same = Vector2.DistanceSquared(start, flownStart) < 1e-4f && Vector2.DistanceSquared(launch, flownVelocity) < 9e-4f
            && spin == flownSpin && (fuse == flownFuse || MathF.Abs(fuse - flownFuse) < 0.05f) && frame == me.Submarine;
        if (wasShown && !walls && (same ? now - flownAt < 0.25 : now - flownAt < flightCost / FlightBudget))
        {
            shown = true;
            return;
        }
        frame = me.Submarine;
        if (walls)
        {
            CopyWalls(start, wallsReach, source, now);
        }
        surroundings.Reset(frame);
        var item = new ThrownItem(source, held.body.Density, held.WaterDragCoefficient, held.Rect.Height / 100f, held.body.GetLocalFront());
        long flying = System.Diagnostics.Stopwatch.GetTimestamp();
        result = simulator.Simulate(item, surroundings, start, launch, spin, fuse, Horizon, TicksPerPoint, points, times, strikes);
        double cost = System.Diagnostics.Stopwatch.GetElapsedTime(flying).TotalSeconds;
        flightCost = flightCost <= 0.0 ? cost : flightCost * 0.8 + cost * 0.2;
        (flownStart, flownVelocity, flownSpin, flownFuse, flownAt) = (start, launch, spin, fuse, now);
        shown = result.Count >= 2;
    }

    /// <summary>The walls around the throw copied, and the doors among them watched (an open door's body is off until it shuts).</summary>
    private void CopyWalls(Vector2 start, float wallsReach, FarseerPhysics.Dynamics.Body source, double now)
    {
        simulator.CopyWalls(GameMain.World, start, wallsReach, source);
        float near = wallsReach + DoorReach;
        foreach (Door door in Door.DoorList)
        {
            if (door.Body?.FarseerBody is { } body && MathF.Abs(body.Position.X - start.X) <= near && MathF.Abs(body.Position.Y - start.Y) <= near)
            {
                simulator.WatchDoor(body);
            }
        }
        (wallFrame, wallCenter, wallReach, wallsAt) = (frame, start, wallsReach, now);
    }

    /// <summary>The burst's time at the end, as a label.</summary>
    public void Plan(HudFrame hud, string seconds)
    {
        if (shown && reach > 0f && result.End is ThrowEnd.Fuse or ThrowEnd.Rest)
        {
            Vector2 end = hud.Camera.WorldToScreen(WorldPoint(result.Count - 1));
            hud.Layout.Request(HudLayout.LabelId(Kind, 0), HudLayout.LabelId(Kind, 0), Callouts.Num(end), Callouts.Num(hud.Texts.Tenths(seconds, (int)MathF.Round(fuse * 10f)).Size),
                12f * hud.Scale, below: false, priority: 85);
        }
    }

    public void Draw(SpriteBatch sb, HudFrame hud, string seconds)
    {
        if (!shown || Character.Controlled is not { } me)
        {
            return;
        }
        Pen pen = hud.Pen;
        float s = hud.Scale, width = MathF.Max(1f, Theme.Stroke * s);
        int count = result.Count;
        // A soft glow under a bright core, so the path reads over any background.
        for (int pass = 0; pass < 2; pass++)
        {
            Vector2 previous = hud.Camera.WorldToScreen(WorldPoint(0));
            for (int i = 1; i < count; i++)
            {
                Vector2 next = hud.Camera.WorldToScreen(WorldPoint(i));
                pen.Line(sb, previous, next, Theme.Grenade * (pass == 0 ? 0.16f : 0.95f), width * (pass == 0 ? 5f : 1.6f), shadow: pass == 1);
                previous = next;
            }
        }
        float nextMark = PaceMark;
        for (int i = 1; i < count; i++)
        {
            Vector2 point = hud.Camera.WorldToScreen(WorldPoint(i));
            if (strikes[i])
            {
                pen.Ring(sb, point, 4.5f * s, Theme.Ink * 0.9f, width * 1.2f, 12);
            }
            if (times[i] >= nextMark && i < count - 1)
            {
                pen.Dot(sb, point, 2.2f * s, Theme.Ink * 0.85f);
                while (times[i] >= nextMark)
                {
                    nextMark += PaceMark;
                }
            }
        }
        Vector2 end = WorldPoint(count - 1), endScreen = hud.Camera.WorldToScreen(end);
        if (reach > 0f && result.End is ThrowEnd.Fuse or ThrowEnd.Rest)
        {
            Color color = Vector2.Distance(me.WorldPosition, end) <= reach ? Theme.Hostile : Theme.Grenade;
            for (int i = 0; i < 8; i++)
            {
                var ray = new Vector2(MathF.Cos(i * MathF.PI / 4f), MathF.Sin(i * MathF.PI / 4f));
                pen.Line(sb, endScreen + ray * (8f * s * 0.45f), endScreen + ray * 8f * s, color, width * 1.3f);
            }
            pen.Dot(sb, endScreen, 8f * s * 0.3f, color);
            if (hud.Layout.TryGet(HudLayout.LabelId(Kind, 0), out LaidLabel label))
            {
                var (text, size) = hud.Texts.Tenths(seconds, (int)MathF.Round(fuse * 10f));
                Callouts.Leader(pen, sb, endScreen, label, color * 0.6f, width, 14f * s);
                pen.Text(sb, GUIStyle.SmallFont, text, Callouts.Centred(label, size.X, 0f), color, Vector2.Zero, size);
            }
        }
        else if (result.End == ThrowEnd.Rest)
        {
            float a = 5f * s;
            pen.Line(sb, endScreen - new Vector2(a), endScreen + new Vector2(a), Theme.Grenade, width * 1.4f);
            pen.Line(sb, endScreen + new Vector2(-a, a), endScreen + new Vector2(a, -a), Theme.Grenade, width * 1.4f);
        }
    }

    /// <summary>A point of the throw in world display units: it flies in the thrower's submarine's space, if any.</summary>
    private Vector2 WorldPoint(int i) => points[i] * 100f + (frame is { Removed: false } sub ? sub.Position : Vector2.Zero);

    private static NumVector2 Num(Vector2 v) => new(v.X, v.Y);
}
