using System.Globalization;
using Barohaka.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.Core.Geometry;
using Barohaka.Core.Settings;
using Barohaka.Localization;
using Barohaka.Rendering;
using Barohaka.Runtime;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Combat;

/// <summary>
/// Grenades, both ways.
/// <para>
/// Every armed grenade near the player (thrown, lying or rolling, or held with its pin pulled, by anyone) gets a warning:
/// a yellow triangle over it with the seconds left, pulsing faster as they run out, and a ring at its blast's reach; red
/// when the player stands inside that reach. Out of view but close, a chevron at the screen edge points to it with the
/// same countdown. While the player is inside any blast's reach, an alert at the top says so with the time left.
/// </para>
/// <para>
/// While the player aims a throwable item, its throw is drawn as the game will fly it: released where the game releases
/// it (past the throwing hand as the swing passes level, learnt from the player's own throws), in the direction the game
/// that runs the throw takes (a server rebuilds a remote player's cursor from the aim's angle alone), then flown by the
/// game's own physics engine with the item's real body among copies of the walls around (<see cref="ThrowSimulator"/>):
/// a grenade's box tumbles, strikes corners, bounces, slides, drops through holes and over ledges, is slowed by water,
/// until its fuse burns out or it comes to rest. Marks every half second show its pace, rings where it strikes; at the
/// end, the burst (red when it would take the player) and its time. Each throw is written to throw-log.txt, predicted
/// against seen.
/// </para>
/// </summary>
internal sealed class GrenadeModule : Module, IUpdates, IDrawsHud, IDrawsHudOverlay
{
    private readonly ClientContext context;

    // The armed grenades' times, laid out with the visor's other labels (docs/04-visual-language.md §5): grenades close
    // together, all within reach of the player or all out of it, show the soonest once. Each label's colour this frame.
    private readonly Callouts timers, edgeTimers;
    private readonly List<Color> timerColors = [];
    private readonly List<(Color Color, Vector2 Direction)> edgeArrows = [];

    public GrenadeModule(ClientContext context)
    {
        this.context = context;
        log = new AimLog(System.IO.Path.GetDirectoryName(context.Settings.Path)!, "throw");
        timers = new Callouts(context.Labels, below: false);
        edgeTimers = new Callouts(context.Labels, below: true);
    }

    /// <summary>Armed explosives farther than this from the player are not watched, display units (60 m).</summary>
    private const float Range = 6000f;

    private const double ScanSeconds = 0.1;

    /// <summary>Seconds from the throw's click to the release: the raised arm swings down to level at 15 rad/s (<c>Throwable.Update</c>).</summary>
    private const float ReleaseDelay = MathF.PI / 2f / 15f;

    /// <summary>
    /// The swing's angle as the item leaves the hand, until a throw of the player's own shows it (radians, the throw's
    /// <c>throwAngle</c>): the tick the swing passes level drops the item where the previous tick left the arm, held for
    /// 0.07 and lagging a little behind its pull.
    /// </summary>
    private const float ReleaseAngle = 0.15f;

    /// <summary>The throwing hand's spin as it lets go, rad/s, facing right (negative: the arm swings down), until seen.</summary>
    private const float ReleaseSpin = -12f;

    /// <summary>How much a new throw of the player's own moves the learnt release.</summary>
    private const float Learning = 0.5f;

    /// <summary>A release seen this far (sim units) from where it was expected is not learnt from: something else moved the arm.</summary>
    private const float Implausible = 0.6f;

    /// <summary>
    /// The walls copied for the prediction reach as far as the throw can go (its speed's range on the flat, half as much
    /// again for bounces and rolling, and a margin), within these bounds, sim units; they are copied again this often, and
    /// on the tick a door or hatch among them opens or shuts. A grenade (10.5 m/s) gets about 20 m, not the whole
    /// submarine: a flight's cost grows with the walls it is flown among.
    /// </summary>
    private const float MinWallReach = 8f, MaxWallReach = 30f;

    private const double WallSeconds = 1.5;

    /// <summary>Half a door's or hatch's length at most, sim units: one centred this far past the copied walls may still reach among them.</summary>
    private const float DoorReach = 3f;

    /// <summary>
    /// The share of the game's time the prediction may take: flown again on every tick the aim moves while one flight
    /// costs less than this share of a tick (as usual), spaced out in a crowded place where it costs more.
    /// </summary>
    private const double FlightBudget = 0.12;

    /// <summary>The throw's swing angle when the arm is raised, ready (<c>Throwable</c>).</summary>
    private const float Raised = MathF.PI / 2f;

    /// <summary><c>Throwable.ThrowState.Throwing</c>: the swing is under way.</summary>
    private const int Swinging = 2;

    /// <summary>Longest throw predicted, seconds.</summary>
    private const float ThrowHorizon = 8f;

    private const int ThrowTicksPerPoint = 2, MaxThrowPoints = 320;

    /// <summary>Seconds between the pace marks along a predicted throw.</summary>
    private const float PaceMark = 0.5f;

    /// <summary>A grenade's fuse this long or longer pulses slowest.</summary>
    private const float CalmSeconds = 4f;

    private static readonly System.Reflection.FieldInfo? RightShoulder = AccessTools.Field(typeof(AnimController), "rightShoulder");
    private static readonly System.Reflection.FieldInfo? LeftShoulder = AccessTools.Field(typeof(AnimController), "leftShoulder");

    // The game's Throwable component is internal: found by its type, read through its public properties.
    private static readonly Type? ThrowableType = AccessTools.TypeByName("Barotrauma.Items.Components.Throwable");
    private static readonly System.Reflection.PropertyInfo? ThrowForce = ThrowableType is null ? null : AccessTools.Property(ThrowableType, "ThrowForce");
    private static readonly System.Reflection.PropertyInfo? CurrentThrower = ThrowableType is null ? null : AccessTools.Property(ThrowableType, "CurrentThrower");
    private static readonly System.Reflection.FieldInfo? SwingAngle = ThrowableType is null ? null : AccessTools.Field(ThrowableType, "throwAngle");
    private static readonly System.Reflection.FieldInfo? SwingState = ThrowableType is null ? null : AccessTools.Field(ThrowableType, "throwState");

    private readonly record struct Armed(Item Item, Fuse Fuse, float Reach);

    /// <summary>
    /// The throwing arm after a tick, in the thrower's physics space: the shoulder joint, the hand and upper arm (whose
    /// positions place the item as it leaves, <c>Holdable.Drop</c>), the torso's rotation, facing, the swing's angle
    /// and state, the hand's spin.
    /// </summary>
    private readonly record struct ArmPose(Item Item, Point Grip, Vector2 Shoulder, Vector2 Hand, Vector2 UpperArm, float Torso, float Dir, float Swing, int State, float Spin, double Time);

    /// <summary>A release learnt from the player's throws: the drop point from the raised shoulder, in the torso's frame facing right; the hand's spin.</summary>
    private readonly record struct Learnt(Vector2 Release, float Spin);

    private readonly Explosives explosives = new();
    private readonly List<Armed> armed = [];
    private readonly ThrowSimulator simulator = new(new Vector2(0f, -9.82f));
    private readonly HullSurroundings surroundings = new();
    private readonly AimLog log;
    private readonly Vector2[] throwPoints = new Vector2[MaxThrowPoints];
    private readonly float[] throwTimes = new float[MaxThrowPoints];
    private readonly bool[] throwImpacts = new bool[MaxThrowPoints];
    private Submarine? wallFrame;
    private Vector2 wallCenter;
    private float wallReach;
    private double wallsAt = double.NegativeInfinity;

    /// <summary>What a flight costs lately, seconds (smoothed).</summary>
    private double flightCost;

    // What the shown prediction was flown from: the same again is not flown again (a still aim costs nothing).
    private Vector2 flownStart, flownVelocity;
    private float flownSpin, flownFuse;
    private double flownAt = double.NegativeInfinity;

    // The arm last tick and at its last steady raise (the swing turns it from there); the releases learnt from the
    // player's throws, by how the item is held (its aim position: the arm's pose depends on it alone).
    private ArmPose? lastArm, raisedArm;
    private readonly Dictionary<Point, Learnt> learnt = new();

    // The throw being watched, for the log: what was predicted when it left the hand, and where it was last seen.
    private Item? watched;
    private Vector2 watchedEnd, watchedLast;
    private float watchedSeconds;
    private double watchedSince;
    private ThrowEnd watchedEndKind;
    private Submarine? watchedFrame;
    private ThrowResult throwResult;
    private bool throwShown;
    private float throwFuse, throwReach;
    private Submarine? throwFrame;
    private double nextScan;
    private int textVersion = -1;
    private string seconds = "{0} s", alertFormat = "{0}", alertText = "";
    private int alertTenths = -1;
    private Vector2 alertSize;

    public override string Name => "grenades";

    /// <summary>Part of the smart vision's visor: only while it is on.</summary>
    public override bool IsWanted(BarohakaSettings settings) =>
        settings.General.Vision && settings.Hud.Grenades && settings.Camera.Sight == SightMode.NightVision;

    /// <summary>The members read here that the game does not expose (the throwing arm's shoulder, the throwable); enumerated by the game tests.</summary>
    internal static IEnumerable<(string Name, System.Reflection.MemberInfo? Member)> Targets()
    {
        yield return ("AnimController.rightShoulder", RightShoulder);
        yield return ("AnimController.leftShoulder", LeftShoulder);
        yield return ("Throwable", ThrowableType);
        yield return ("Throwable.ThrowForce", ThrowForce);
        yield return ("Throwable.CurrentThrower", CurrentThrower);
        yield return ("Throwable.throwAngle", SwingAngle);
        yield return ("Throwable.throwState", SwingState);
    }

    /// <summary>The item's throwable component (the game's internal <c>Throwable</c>), as the <see cref="Holdable"/> it is.</summary>
    private static Holdable? ThrowableOf(Item item)
    {
        if (ThrowableType is null)
        {
            return null;
        }
        foreach (ItemComponent component in item.Components)
        {
            if (ThrowableType.IsInstanceOfType(component))
            {
                return component as Holdable;
            }
        }
        return null;
    }

    protected internal override void OnRoundChanged()
    {
        armed.Clear();
        timers.Forget();
        edgeTimers.Forget();
        explosives.Clear();
        fused.Clear();
        fusedAt = double.NegativeInfinity;
        throwShown = false;
        lastArm = raisedArm = null;
        watched = null;
        wallsAt = double.NegativeInfinity;
    }

    protected internal override void OnDisable()
    {
        armed.Clear();
        throwShown = false;
        lastArm = raisedArm = null;
        watched = null;
        log.Close();
    }

    public void Update(float deltaTime)
    {
        Character? me = Character.Controlled;
        double now = Timing.TotalTime;
        if (now >= nextScan)
        {
            nextScan = now + ScanSeconds;
            Scan(me);
        }
        WatchArm(me, now);
        PredictThrow(me);
        Watch(now);
    }

    // Items of a fused kind, taken from the whole level once a second; the scan walks only these.
    private readonly List<Item> fused = [];
    private double fusedAt = double.NegativeInfinity;

    /// <summary>Armed explosives within range: thrown, lying, or held with the fuse burning.</summary>
    private void Scan(Character? me)
    {
        armed.Clear();
        if (me is null)
        {
            return;
        }
        if (Timing.TotalTime - fusedAt >= 1.0)
        {
            fusedAt = Timing.TotalTime;
            fused.Clear();
            foreach (Item item in Item.ItemList)
            {
                if (!item.Removed && explosives.FuseOf(item.Prefab) is not null)
                {
                    fused.Add(item);
                }
            }
        }
        foreach (Item item in fused)
        {
            if (item.Removed || explosives.FuseOf(item.Prefab) is not { } fuse || Explosives.Remaining(item, fuse) is null
                || Vector2.DistanceSquared(item.WorldPosition, me.WorldPosition) > Range * Range)
            {
                continue;
            }
            Character? thrower = (ThrowableOf(item) is { } throwable ? CurrentThrower?.GetValue(throwable) as Character : null)
                ?? item.ParentInventory?.Owner as Character;
            armed.Add(new Armed(item, fuse, Explosives.Reach(item, fuse, thrower)));
        }
    }

    /// <summary>
    /// The throw the player is aiming, as the game will make it: from where the item will leave the hand
    /// (<see cref="ReleasePoint"/>), toward the cursor as the game running the throw knows it, with <c>ThrowForce</c> (less
    /// aimed down) and the hand's spin, flown by the game's engine among the walls around; its fuse, if it has one, lit at
    /// the release, or already burning in the hand less the swing.
    /// </summary>
    private void PredictThrow(Character? me)
    {
        bool shown = throwShown;
        throwShown = false;
        if (me is null || me.IsDead || me.IsIncapacitated || context.FreeCameraActive || !me.IsKeyDown(InputType.Aim)
            || lastArm is not { } arm || arm.Item.body?.FarseerBody is not { } source || ThrowableOf(arm.Item) is not { } throwable)
        {
            return;
        }
        Item held = arm.Item;
        // The arm raised and ready, which the swing turns down; during the swing, where it started.
        ArmPose basis = raisedArm is { } raised && raised.Item == held && raised.Dir == arm.Dir ? raised : arm;
        Vector2 start = ReleasePoint(basis, arm.State == Swinging ? basis : arm);

        Vector2 origin = me.Submarine?.Position ?? Vector2.Zero;
        NumVector2 direction = ThrowRelease.Direction(Num(me.Position), Num(me.AimRefPosition), Num(me.CursorWorldPosition - origin),
            remote: GameMain.NetworkMember is { IsClient: true });
        if (direction == NumVector2.Zero)
        {
            return;
        }
        float force = ThrowForce?.GetValue(throwable) is float throwForce ? throwForce : 1f;
        NumVector2 velocity = ThrowRelease.LaunchVelocity(direction, force);

        throwFuse = float.PositiveInfinity;
        throwReach = 0f;
        if (explosives.FuseOf(held.Prefab) is { } fuse)
        {
            throwFuse = Explosives.Remaining(held, fuse) is { } burning ? MathF.Max(burning - ReleaseDelay, 0f) : MathF.Max(held.Condition, 0f) / fuse.Rate;
            throwReach = Explosives.Reach(held, fuse, me);
        }
        double now = Timing.TotalTime;
        var launch = new Vector2(velocity.X, velocity.Y);
        float spin = (learnt.TryGetValue(arm.Grip, out Learnt known) ? known.Spin : ReleaseSpin) * arm.Dir;
        float speed = MathF.Min(force * GamePhysics.ThrowImpulseFactor, GamePhysics.MaxThrowSpeed);
        float reach = Math.Clamp(speed * speed / 9.82f * 1.5f + 3f, MinWallReach, MaxWallReach);
        bool walls = wallFrame != me.Submarine || now - wallsAt >= WallSeconds || Vector2.DistanceSquared(wallCenter, start) > 25f
            || MathF.Abs(reach - wallReach) > 1f || simulator.DoorsChanged();
        // Within 1 cm and 0.03 m/s of the last flight the drawn arc would not change visibly (the arm sways all the time).
        bool same = Vector2.DistanceSquared(start, flownStart) < 1e-4f && Vector2.DistanceSquared(launch, flownVelocity) < 9e-4f
            && spin == flownSpin && (throwFuse == flownFuse || MathF.Abs(throwFuse - flownFuse) < 0.05f) && throwFrame == me.Submarine;
        // Flown again on every tick what it starts from changes (the arc follows the aim at the game's pace), unless the
        // flights take more than their share of the time; unchanged, a few times a second anyway (rooms flood).
        if (shown && !walls && (same ? now - flownAt < 0.25 : now - flownAt < flightCost / FlightBudget))
        {
            throwShown = true;
            return;
        }
        throwFrame = me.Submarine;
        if (walls)
        {
            simulator.CopyWalls(GameMain.World, start, reach, source);
            // Open or shut: an open door's body is switched off, out of the copy, until it shuts.
            float near = reach + DoorReach;
            foreach (Door door in Door.DoorList)
            {
                if (door.Body?.FarseerBody is { } body && MathF.Abs(body.Position.X - start.X) <= near && MathF.Abs(body.Position.Y - start.Y) <= near)
                {
                    simulator.WatchDoor(body);
                }
            }
            wallFrame = throwFrame;
            wallCenter = start;
            wallReach = reach;
            wallsAt = now;
        }
        surroundings.Reset(throwFrame);
        var item = new ThrownItem(source, held.body.Density, held.WaterDragCoefficient, held.Rect.Height / 100f, held.body.GetLocalFront());
        long flying = System.Diagnostics.Stopwatch.GetTimestamp();
        throwResult = simulator.Simulate(item, surroundings, start, launch, spin, throwFuse, ThrowHorizon, ThrowTicksPerPoint,
            throwPoints, throwTimes, throwImpacts);
        double cost = System.Diagnostics.Stopwatch.GetElapsedTime(flying).TotalSeconds;
        flightCost = flightCost <= 0.0 ? cost : flightCost * 0.8 + cost * 0.2;
        (flownStart, flownVelocity, flownSpin, flownFuse, flownAt) = (start, launch, spin, throwFuse, now);
        throwShown = throwResult.Count >= 2;
    }

    /// <summary>
    /// Where the item will leave the hand, the arm raised and ready as in <paramref name="basis"/>, the body where
    /// <paramref name="body"/> has it: the drop point learnt from the player's own throws, else the raised arm turned about
    /// its shoulder down to <see cref="ReleaseAngle"/> and the item set past the hand (<c>Holdable.Drop</c>).
    /// </summary>
    private Vector2 ReleasePoint(in ArmPose basis, in ArmPose body)
    {
        if (learnt.TryGetValue(basis.Grip, out Learnt known))
        {
            return body.Shoulder + FromFrame(known.Release, body.Torso, body.Dir);
        }
        float turn = ReleaseAngle - basis.Swing;
        Vector2 hand = body.Shoulder + FromFrame(Rotate(ToFrame(basis.Hand - basis.Shoulder, basis.Torso, basis.Dir), turn), body.Torso, body.Dir);
        Vector2 upper = body.Shoulder + FromFrame(Rotate(ToFrame(basis.UpperArm - basis.Shoulder, basis.Torso, basis.Dir), turn), body.Torso, body.Dir);
        return Xna(ThrowRelease.DropPoint(Num(hand), Num(upper)));
    }

    /// <summary>
    /// Follows the throwing arm tick by tick. The tick after a swing's last the item has left the hand, placed by the arm
    /// as that last tick left it: that drop point (relative to the raised arm the swing started from) and the hand's spin
    /// are learnt, and the throw is watched for the log.
    /// </summary>
    private void WatchArm(Character? me, double now)
    {
        ArmPose? previous = lastArm;
        lastArm = me is null || me.IsDead ? null : Arm(me, now);
        if (lastArm is { State: not Swinging } ready && ready.Swing >= Raised - 0.02f)
        {
            raisedArm = ready;
        }
        if (me is null || previous is not { State: Swinging } swing || me.HeldItems.Contains(swing.Item) || swing.Item.Removed
            || ThrowableOf(swing.Item) is not { } throwable || CurrentThrower?.GetValue(throwable) != me)
        {
            return;
        }
        Vector2 drop = Xna(ThrowRelease.DropPoint(Num(swing.Hand), Num(swing.UpperArm)));
        System.Text.StringBuilder line = Line("release", swing.Item);
        if (raisedArm is { } raised && raised.Item == swing.Item && raised.Dir == swing.Dir && raised.Grip == swing.Grip && now - raised.Time < 3.0)
        {
            Vector2 expected = ReleasePoint(raised, raised);
            float off = Vector2.Distance(expected, drop);
            Vector2 seen = ToFrame(drop - raised.Shoulder, raised.Torso, raised.Dir);
            bool plausible = off < Implausible;
            if (plausible)
            {
                float spin = swing.Spin * swing.Dir;
                learnt[swing.Grip] = learnt.TryGetValue(swing.Grip, out Learnt old)
                    ? new Learnt(Vector2.Lerp(old.Release, seen, Learning), MathHelper.Lerp(old.Spin, spin, Learning))
                    : new Learnt(seen, spin);
            }
            line.Append(" expectedOff=").Append(Fixed(off)).Append(plausible ? " learnt" : " ignored")
                .Append(" release=").Append(Fixed(seen.X)).Append(',').Append(Fixed(seen.Y))
                .Append(" spin=").Append(Fixed(swing.Spin * swing.Dir));
        }
        if (throwShown && throwResult.Count >= 2)
        {
            Vector2 shown = throwPoints[0];
            line.Append(" shownOff=").Append(Fixed(Vector2.Distance(shown, drop)))
                .Append(" remote=").Append(GameMain.NetworkMember is { IsClient: true } ? '1' : '0');
            watched = swing.Item;
            watchedSince = now;
            watchedFrame = throwFrame;
            watchedEnd = throwPoints[throwResult.Count - 1] * 100f;
            watchedEndKind = throwResult.End;
            watchedSeconds = throwResult.Seconds;
            watchedLast = InFrame(swing.Item, watchedFrame);
            line.Append(" predicted=").Append(watchedEndKind).Append('@').Append(Fixed(watchedSeconds)).Append('s');
        }
        log.Flush();
    }

    /// <summary>The watched throw, for the log: where it burst (it is gone) or lay when the prediction ended, against the prediction.</summary>
    private void Watch(double now)
    {
        if (watched is null)
        {
            return;
        }
        float seconds = (float)(now - watchedSince);
        if (!watched.Removed)
        {
            watchedLast = InFrame(watched, watchedFrame);
            if (seconds < watchedSeconds + 1.5f)
            {
                return;
            }
        }
        System.Text.StringBuilder line = Line(watched.Removed ? "burst" : "lies", watched);
        line.Append(" after=").Append(Fixed(seconds)).Append("s predicted=").Append(watchedEndKind).Append('@').Append(Fixed(watchedSeconds))
            .Append("s off=").Append(Fixed(Vector2.Distance(watchedEnd, watchedLast) / 100f)).Append("m dx=")
            .Append(Fixed((watchedLast.X - watchedEnd.X) / 100f)).Append(" dy=").Append(Fixed((watchedLast.Y - watchedEnd.Y) / 100f))
            .Append(watchedFrame == watched.Submarine ? "" : " frameChanged");
        log.Flush();
        watched = null;
    }

    /// <summary>An item's position in a submarine's frame (display units; the world's when null): subs move, their insides with them.</summary>
    private static Vector2 InFrame(Item item, Submarine? frame) =>
        item.Submarine == frame ? item.Position : item.WorldPosition - (frame is { Removed: false } ? frame.Position : Vector2.Zero);

    private System.Text.StringBuilder Line(string what, Item item) => log.Begin(what).Append(' ').Append(item.Prefab.Identifier.Value);

    private static string Fixed(float value) => value.ToString("0.000", CultureInfo.InvariantCulture);

    /// <summary>The throwing arm now (the hand that holds a throwable item, as <c>Holdable.Drop</c> picks it), or null.</summary>
    private static ArmPose? Arm(Character me, double now)
    {
        if (SwingAngle is null || SwingState is null)
        {
            return null;
        }
        foreach (Item item in me.HeldItems)
        {
            if (ThrowableOf(item) is not { } throwable)
            {
                continue;
            }
            bool left = me.Inventory.IsInLimbSlot(item, InvSlotType.LeftHand);
            AnimController body = me.AnimController;
            if (body.GetLimb(left ? LimbType.LeftHand : LimbType.RightHand) is not { } hand
                || body.GetLimb(left ? LimbType.LeftArm : LimbType.RightArm) is not { } upper
                || (left ? LeftShoulder : RightShoulder)?.GetValue(body) is not LimbJoint shoulder)
            {
                return null;
            }
            Limb torso = body.GetLimb(LimbType.Torso) ?? body.MainLimb;
            Vector2 grip = (throwable as Holdable)?.AimPos ?? Vector2.Zero;
            return new ArmPose(item, new Point((int)MathF.Round(grip.X), (int)MathF.Round(grip.Y)), shoulder.WorldAnchorA, hand.SimPosition, upper.SimPosition, torso.Rotation, body.Dir,
                SwingAngle.GetValue(throwable) is float swing ? swing : Raised, Convert.ToInt32(SwingState.GetValue(throwable), CultureInfo.InvariantCulture),
                hand.body.AngularVelocity, now);
        }
        return null;
    }

    /// <summary>A vector in the torso's frame, as if facing right (a body facing left is its mirror image).</summary>
    private static Vector2 ToFrame(Vector2 vector, float torso, float dir)
    {
        Vector2 local = Rotate(vector, -torso);
        return new Vector2(local.X * dir, local.Y);
    }

    private static Vector2 FromFrame(Vector2 framed, float torso, float dir) => Rotate(new Vector2(framed.X * dir, framed.Y), torso);

    private static Vector2 Rotate(Vector2 vector, float angle)
    {
        float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
        return new Vector2(vector.X * cos - vector.Y * sin, vector.X * sin + vector.Y * cos);
    }

    private static NumVector2 Num(Vector2 vector) => new(vector.X, vector.Y);

    private static Vector2 Xna(NumVector2 vector) => new(vector.X, vector.Y);

    /// <summary>A predicted throw's point in world display units: its physics space is the thrower's submarine's, if any.</summary>
    private Vector2 WorldPoint(int i, Vector2 offset) => throwPoints[i] * 100f + offset;

    public void DrawHud(SpriteBatch spriteBatch, Camera cam)
    {
        if (!throwShown || Character.Controlled is not { } me)
        {
            return;
        }
        RefreshTexts();
        float s = Draw.Scale;
        float width = MathF.Max(1f, Theme.Stroke * s);
        Vector2 offset = throwFrame is { Removed: false } frame ? frame.Position : Vector2.Zero;
        int count = throwResult.Count;

        // A soft glow under a bright core, so the path reads over any background.
        for (int pass = 0; pass < 2; pass++)
        {
            Vector2 previous = cam.WorldToScreen(WorldPoint(0, offset));
            for (int i = 1; i < count; i++)
            {
                Vector2 next = cam.WorldToScreen(WorldPoint(i, offset));
                if (pass == 0)
                {
                    Draw.Line(spriteBatch, previous, next, Theme.Grenade * 0.16f, width * 5f, shadow: false);
                }
                else
                {
                    Draw.Line(spriteBatch, previous, next, Theme.Grenade * 0.95f, width * 1.6f);
                }
                previous = next;
            }
        }
        // Its pace (a mark every half second) and where it strikes something (a ring).
        float nextMark = PaceMark;
        for (int i = 1; i < count; i++)
        {
            Vector2 point = cam.WorldToScreen(WorldPoint(i, offset));
            if (throwImpacts[i])
            {
                Draw.Ring(spriteBatch, point, 4.5f * s, Theme.Ink * 0.9f, width * 1.2f, 12);
            }
            if (throwTimes[i] >= nextMark && i < count - 1)
            {
                Draw.Dot(spriteBatch, point, 2.2f * s, Theme.Ink * 0.85f);
                while (throwTimes[i] >= nextMark)
                {
                    nextMark += PaceMark;
                }
            }
        }
        Vector2 end = WorldPoint(count - 1, offset);
        Vector2 endScreen = cam.WorldToScreen(end);
        if (throwReach > 0f && throwResult.End is ThrowEnd.Fuse or ThrowEnd.Rest)
        {
            // Where it bursts, with the seconds from the release: red when the blast would take the player.
            bool danger = Vector2.Distance(me.WorldPosition, end) <= throwReach;
            Color color = danger ? Theme.Hostile : Theme.Grenade;
            Burst(spriteBatch, endScreen, 8f * s, color, width * 1.3f);
            var (text, size) = context.TextCache.Tenths(seconds, (int)MathF.Round(throwFuse * 10f));
            Draw.Text(spriteBatch, GUIStyle.SmallFont, text, endScreen + new Vector2(10f * s, -10f * s), color, new Vector2(0f, 1f), size);
        }
        else if (throwResult.End == ThrowEnd.Rest)
        {
            float arm = 5f * s;
            Draw.Line(spriteBatch, endScreen - new Vector2(arm), endScreen + new Vector2(arm), Theme.Grenade, width * 1.4f);
            Draw.Line(spriteBatch, endScreen + new Vector2(-arm, arm), endScreen + new Vector2(arm, -arm), Theme.Grenade, width * 1.4f);
        }
    }

    public void DrawHudOverlay(SpriteBatch spriteBatch, Camera cam)
    {
        Character? me = Character.Controlled;
        if (armed.Count == 0 || me is null)
        {
            return;
        }
        RefreshTexts();
        float s = Draw.Scale;
        float width = MathF.Max(1f, Theme.Stroke * 1.2f * s);
        var screen = new Rectangle(0, 0, GameMain.GraphicsWidth, GameMain.GraphicsHeight);
        Vector2 center = new(screen.Width / 2f, screen.Height / 2f);
        float time = (float)Timing.TotalTime;
        float soonest = float.PositiveInfinity;
        timers.Begin(s);
        edgeTimers.Begin(s);
        timerColors.Clear();
        edgeArrows.Clear();
        foreach (Armed grenade in armed)
        {
            if (grenade.Item.Removed || Explosives.Remaining(grenade.Item, grenade.Fuse) is not { } left)
            {
                continue;
            }
            Vector2 at = grenade.Item.DrawPosition;
            float distance = Vector2.Distance(me.WorldPosition, at);
            bool inside = distance <= grenade.Reach;
            if (inside)
            {
                soonest = MathF.Min(soonest, left);
            }
            Color color = inside ? Theme.Hostile : Theme.Grenade;
            float pulse = 0.7f + 0.3f * MathF.Sin(time * (5f + 10f * Math.Clamp(1f - left / CalmSeconds, 0f, 1f)));
            Vector2 size = context.TextCache.Tenths(seconds, (int)MathF.Ceiling(left * 10f)).Size;
            Vector2 point = cam.WorldToScreen(at);
            if (screen.Contains(point.ToPoint()))
            {
                float radius = Vector2.Distance(cam.WorldToScreen(at + new Vector2(grenade.Reach, 0f)), point);
                Draw.Ring(spriteBatch, point, MathF.Max(radius, 8f * s), color * (0.32f * pulse), width, 48);
                Vector2 sign = point - new Vector2(0f, 24f * s);
                Draw.Warning(spriteBatch, sign, 9f * s, color * pulse, width);
                // The time over the sign's top, the mark reaching down to the grenade.
                timers.Add(grenade.Item.ID, inside ? 1 : 0, sign - new Vector2(0f, 9f * s), size, left, 33f * s);
                timerColors.Add(color);
                continue;
            }
            // Out of view: a chevron at the screen edge while it is close enough to matter.
            if (distance > grenade.Reach * 1.5f + 500f || !ScreenEdge.Toward(point, 40f * s, out Vector2 tip, out Vector2 direction))
            {
                continue;
            }
            Draw.Chevron(spriteBatch, tip, direction, 13f * s, color * pulse, width * 1.2f);
            Vector2 sign2 = tip - direction * 28f * s;
            Draw.Warning(spriteBatch, sign2, 8f * s, color * pulse, width);
            Vector2 under = sign2 + new Vector2(0f, 10f * s);
            edgeTimers.Add(grenade.Item.ID, inside ? 1 : 0, under, under - new Vector2(size.X / 2f, 0f), under + new Vector2(size.X / 2f, size.Y), left);
            edgeArrows.Add((color, direction));
        }
        timers.Join();
        for (int n = 0; n < timers.Groups; n++)
        {
            LabelSet.Group group = timers[n];
            Color color = timerColors[group.First];
            var (text, size) = context.TextCache.Tenths(seconds, (int)MathF.Ceiling(group.Near * 10f));
            Vector2 over = timers.Point(group.First);
            if (group.Count > 1)
            {
                over = new Vector2(group.Middle, group.Top - Callouts.CombRise * s);
                Draw.Comb(spriteBatch, timers.Points(group), over.Y, color * 0.6f, width);
            }
            Draw.Text(spriteBatch, GUIStyle.SmallFont, text, timers.Place(spriteBatch, over, size, color * 0.6f, width), color, new Vector2(0.5f, 1f), size);
        }
        edgeTimers.Join();
        for (int n = 0; n < edgeTimers.Groups; n++)
        {
            LabelSet.Group group = edgeTimers[n];
            var (text, size) = context.TextCache.Tenths(seconds, (int)MathF.Ceiling(group.Near * 10f));
            var (color, direction) = edgeArrows[group.First];
            var under = new Vector2(group.Middle, group.Top);
            under.Y += edgeTimers.PlaceAtEdge(under - new Vector2(size.X / 2f, 0f), under + new Vector2(size.X / 2f, size.Y), direction);
            Draw.Text(spriteBatch, GUIStyle.SmallFont, text, under, color, new Vector2(0.5f, 0f), size);
        }
        if (float.IsFinite(soonest))
        {
            DrawAlert(spriteBatch, soonest, time, s);
        }
    }

    /// <summary>Inside a blast's reach: an alert at the top with the time left (the soonest burst).</summary>
    private void DrawAlert(SpriteBatch sb, float left, float time, float s)
    {
        int tenths = (int)MathF.Ceiling(left * 10f);
        if (tenths != alertTenths)
        {
            alertTenths = tenths;
            alertText = string.Format(CultureInfo.InvariantCulture, alertFormat, context.TextCache.Tenths(seconds, tenths).Text);
            alertSize = context.TextCache.Measure(alertText);
        }
        float pulse = 0.75f + 0.25f * MathF.Sin(time * 12f);
        // Below the smart vision's hazard alert (110), so both read when both apply.
        var at = new Vector2(GameMain.GraphicsWidth / 2f, 150f * s);
        Draw.Fill(sb, at - new Vector2(alertSize.X / 2f + 12f * s, 4f * s), at + new Vector2(alertSize.X / 2f + 12f * s, alertSize.Y + 4f * s), Theme.Shadow * 0.6f);
        Draw.Warning(sb, at + new Vector2(-alertSize.X / 2f - 24f * s, alertSize.Y / 2f), 7f * s, Theme.Hostile * pulse, MathF.Max(1f, Theme.Stroke * 1.2f * s));
        Draw.Text(sb, GUIStyle.SmallFont, alertText, at, Theme.Hostile * pulse, new Vector2(0.5f, 0f), alertSize);
    }

    /// <summary>A burst: eight short rays around a dot.</summary>
    private static void Burst(SpriteBatch sb, Vector2 at, float size, Color color, float width)
    {
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.PI / 4f;
            var ray = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            Draw.Line(sb, at + ray * (size * 0.45f), at + ray * size, color, width);
        }
        Draw.Dot(sb, at, size * 0.3f, color);
    }

    private void RefreshTexts()
    {
        if (textVersion == Texts.Localizer.Version)
        {
            return;
        }
        textVersion = Texts.Localizer.Version;
        seconds = Texts.Get("unit.seconds");
        alertFormat = Texts.Get("grenade.alert");
        alertTenths = -1;
    }

    /// <summary>The thrower's rooms, as a thrown item finds them (<c>Item.FindHull</c>, <c>Item.ApplyWaterForces</c>).</summary>
    private sealed class HullSurroundings : IThrowSurroundings
    {
        /// <summary>How far past a submarine's borders an item out of its rooms still counts as inside it, display units.</summary>
        private const int BorderMargin = 100;

        private Submarine? frame;
        private Hull? last;

        /// <summary>For a throw from inside <paramref name="submarine"/> (null: open water).</summary>
        public void Reset(Submarine? submarine)
        {
            frame = submarine;
            last = null;
        }

        public Place Locate(Vector2 position, out float waterLine)
        {
            waterLine = float.NegativeInfinity;
            Vector2 display = position * 100f;
            Hull? hull = Hull.FindHull(display + (frame?.Position ?? Vector2.Zero), last);
            last = hull;
            if (frame is null)
            {
                return hull is null ? Place.Water : Place.Away;
            }
            if (hull is null)
            {
                // Between the rooms (a doorway's depth): the game counts that as open water and flies it on; past the
                // submarine's borders it has left it.
                // Borders: around the submarine's centre, Y its top (up is +Y); its inside is around HiddenSubPosition.
                Rectangle b = frame.Borders;
                var borders = new Rectangle(b.X + (int)frame.HiddenSubPosition.X - BorderMargin, b.Y + (int)frame.HiddenSubPosition.Y + BorderMargin,
                    b.Width + 2 * BorderMargin, b.Height + 2 * BorderMargin);
                return Submarine.RectContains(borders, display, inclusive: true) ? Place.Water : Place.Away;
            }
            if (hull.Submarine != frame)
            {
                return Place.Away;
            }
            waterLine = (hull.Rect.Y - hull.Rect.Height + hull.WaterVolume / hull.Rect.Width) / 100f;
            return Place.Room;
        }
    }
}
