using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.Core.Mathematics;
using Barohaka.Core.Settings;
using Barohaka.Core.Targeting;
using Barohaka.Input;
using Barohaka.Runtime;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Aim;

/// <summary>
/// Prediction and lock for turrets and hand weapons (docs/03-aim-model.md). Every tick: read the operated turret or the
/// aimed hand weapon, discover and solve targets on a budget, and run the lock rules. When locked, the cursor hook commands
/// the angle that makes the barrel or the weapon follow the lead point; the player's cursor only eases toward the followed
/// target (<see cref="PullCursor"/>).
/// </summary>
internal sealed partial class AimModule : Module, IUpdates, ICursorHook, IDrawsHud
{
    /// <summary>Distance of the synthetic cursor from the pivot, display units (the server rebuilds it at 500).</summary>
    private const float CommandCursorDistance = 600f;

    /// <summary>Targets solved per tick besides the locked one.</summary>
    private const int SolvesPerTick = 3;

    /// <summary>Shortest interval between solves of the same unlocked target, seconds.</summary>
    private const double UnlockedSolveInterval = 0.1;

    /// <summary>Interval between obstruction ray casts for the locked target and for the others, seconds.</summary>
    private const double LockedBlockInterval = 0.05, OtherBlockInterval = 0.2;

    /// <summary>Interval between weak-point choices for the locked target, seconds.</summary>
    private const double WeakPointInterval = 0.1;

    /// <summary>A move of the aim point on its part farther than this is a jump, sim units (following the best point nearby moves less).</summary>
    private const float WeakPointJump = WeakPointSelector.FollowReach + 0.05f;

    /// <summary>How long the body stays the aim point after the weak part went out of reach, seconds.</summary>
    private const double WeakPointRetrySeconds = 1;

    /// <summary>Ticks between sending a command and the turret's spring using it (Controller sends the previous value).</summary>
    private const float CommandDelaySeconds = 1f / 60f;

    private readonly ClientContext context;
    private readonly WeaponSnapshot weapon = new();
    private readonly TargetScanner scanner;
    private readonly AimAssist assist = new();
    private Vector2 lastMouse = new(float.NaN);
    private bool assistWasOn;
    private readonly AimHud hud;
    private readonly WeakPointProbe weakPoints = new();
    private readonly RoundMedium medium = new();
    private readonly RoundDefinitions rounds = new();
    private readonly AimLog log;
    private readonly NumVector2[] pathBuffer = new NumVector2[FireControlPicture.MaxPoints];
    private readonly float[] pathTimes = new float[FireControlPicture.MaxPoints];
    private readonly HandShot hand = new();
    private readonly NumVector2[] handBuffer = new NumVector2[HandShot.MaxPoints];
    private double nextPathAt;
    private double lastLogSample = double.NegativeInfinity;
    private Item? unreadTurret;
    private LockCandidate[] candidates = new LockCandidate[16];
    private int candidateCount;
    private Binding? binding;
    private int roundRobin;
    private int handheldFocus = -1;
    private int lastFocus = -1;

    private bool hasWeapon;
    private WeaponKind scannedKind;
    private Submarine? scannedFrame;
    private Item? scannedItem;
    private bool suspended;
    private float latencySeconds;
    private double commandTime = double.NaN;
    private Vector2 commandCursor;
    private float pendingNative;
    private bool pendingValid;

    public AimModule(ClientContext context)
    {
        this.context = context;
        scanner = new TargetScanner(context.Hostility, ThroughBreach);
        hud = new AimHud(context);
        log = new AimLog(System.IO.Path.GetDirectoryName(context.Settings.Path)!);
    }

    public override string Name => "aim";

    // The aimlock is always available (its key, or always on), so the module runs whenever the vision does.
    public override bool IsWanted(BarohakaSettings settings) => settings.General.Vision;

    internal WeaponSnapshot Weapon => weapon;
    internal bool HasWeapon => hasWeapon;
    internal TargetScanner Scanner => scanner;

    /// <summary>The handheld line of fire the fire-control path does not cover (<see cref="HandShot"/>).</summary>
    internal HandShot Hand => hand;
    internal AimAssist Assist => assist;
    internal Binding? LockBinding => binding;

    /// <summary>The last commanded angle (turret convention), for diagnostics.</summary>
    internal float LastCommand => pendingNative;

    protected internal override void OnEnable() => WeaponProbe.Verify();

    protected internal override void OnDisable()
    {
        Reset();
        log.Close();
    }

    protected internal override void OnRoundChanged() => Reset();

    private void Reset()
    {
        // Content packages can change between rounds: round definitions are read again.
        rounds.Clear();
        medium.Clear();
        RestoreZoom();
        hasWeapon = false;
        assist.TurnOff();
        scanner.Clear();
        // Nothing may keep showing the last turret's picture.
        context.FireControl.Active = false;
        context.FireControl.PathCount = 0;
        context.FireControl.HasFocus = false;
        context.FireControl.OwnSubmarine = null;
        GuideTarget = null;
        // What the casts' filters last read: a round's submarines and characters are not held past it.
        hullOf = pathOwn = pathMoving = null;
        launchShooter = pathShooter = handShooter = null;
        hand.Count = 0;
        pendingValid = false;
        commandTime = double.NaN;
    }

    public void Update(float deltaTime)
    {
        double now = Timing.TotalTime;
        Character? me = Character.Controlled;
        Turret? turret = me is null ? null : WeaponProbe.OperatedTurret(me);
        RangedWeapon? handheld = me is null || turret is not null ? null : WeaponProbe.AimedHandheld(me);
        if (me is null || turret is null && handheld is null || me.IsDead || me.IsIncapacitated)
        {
            // Away from the weapon the mode stays as the player left it; only the target goes.
            if (assist.Active)
            {
                assist.TurnOff();
                assistWasOn = true;
            }
            lastMouse = new Vector2(float.NaN);
            hasWeapon = false;
            pendingValid = false;
            context.FireControl.Active = false;
            GuideTarget = null;
            hand.Count = 0;
            RestoreZoom();
            return;
        }
        hasWeapon = turret is not null ? WeaponProbe.TryRead(me, turret, weapon, rounds) : WeaponProbe.TryReadHandheld(me, handheld!, weapon, medium);
        if (turret is not null && !hasWeapon && turret.Item != unreadTurret)
        {
            unreadTurret = turret.Item;
            log.Begin("turret not readable: ").Append(turret.Item.Prefab.Identifier.Value);
            log.Flush();
        }
        if (weapon.Kind != scannedKind || weapon.Frame != scannedFrame || weapon.Item != scannedItem)
        {
            // Targets valid for one weapon are not for the other (an intruder is no turret target).
            scanner.Clear();
            if (assist.Active)
            {
                assist.TurnOff();
                assistWasOn = true;
            }
            scannedKind = weapon.Kind;
            scannedFrame = weapon.Frame;
            scannedItem = weapon.Item;
            pendingValid = false;
            commandTime = double.NaN;
        }
        ApplyZoom(turret is not null);
        // A chat box keeping the keyboard focus does not suspend the lock in play: only menus (the mod's windows too) and focus do.
        suspended = InputGuard.MenuOrUnfocused || InputGuard.Window is not null || context.FreeCameraActive;
        latencySeconds = MeasureLatency();

        scanner.Filter = context.Settings.Current.Aim.Targets;
        scanner.Update(me, weapon, now);
        if (hasWeapon)
        {
            (weapon.BlastRadius, weapon.DangerRadius) = weapon.Round.IsEmpty ? (0f, 0f) : rounds.Blast(weapon.Round);
        }
        SolveTargets(now);
        PlanArea();
        BuildCandidates();

        // Before the lock reads this tick's state: a killing shot ends the lock in the same tick it lands.
        NoteHits(now);

        BarohakaSettings settings = context.Settings.Current;
        binding = Binding.Track(binding, settings.Aim.LockBinding);
        bool pressed = binding!.Pressed();
        // Only with smart vision on (the visor does the targeting); always on, it needs no press and its key does nothing.
        bool usable = Guided && settings.Camera.Sight == SightMode.NightVision;
        bool toggle = pressed && !settings.Aim.LockAlwaysOn && !suspended && !(InputGuard.Typing && !binding.IsMouse) && usable;
        if (usable && (assistWasOn || settings.Aim.LockAlwaysOn) && !assist.Active)
        {
            // Back at a turret or in smart vision with the mode left on (or always on): it resumes without a press.
            assist.Update(true, candidates.AsSpan(0, candidateCount), 0f, now);
            assistWasOn = false;
        }
        // The mouse is followed every tick (menus and alt-tab included): travel made away from the game is no pull.
        float pull = PullAway();
        AssistEvent assistEvent = assist.Update(toggle, candidates.AsSpan(0, candidateCount), suspended ? 0f : pull, now);
        if (!usable && assist.Active)
        {
            // No weapon it guides, or smart vision off: the mode waits until it can work again.
            assist.TurnOff();
            assistWasOn = true;
        }
        hud.OnAssistEvent(assistEvent, now);
        PullCursor(deltaTime);
        WriteLog(pressed && weapon.Kind == WeaponKind.Turret, assistEvent, now);
        PublishFireControl(me, now);
        BuildHandShot(me, now);
    }

    /// <summary>
    /// The player's own mouse movement this tick away from the followed target's mark (negative toward it), reference
    /// pixels: pulling away lets the target go. The target's own motion on screen does not count.
    /// </summary>
    private float PullAway()
    {
        Vector2 mouse = PlayerInput.MousePosition;
        Vector2 previous = lastMouse;
        lastMouse = mouse;
        if (float.IsNaN(previous.X) || assist.TargetId < 0 || !scanner.TryGet(assist.TargetId, out Target followed))
        {
            return 0f;
        }
        Camera cam = GameMain.GameScreen.Cam;
        if (weapon.Kind == WeaponKind.Handheld && followed.Character is not null)
        {
            // Moving the cursor over the followed body (head to waist and back) is not pulling away: it clears the pull.
            Vector2 a = cam.WorldToScreen(followed.BoundsMin), b = cam.WorldToScreen(followed.BoundsMax);
            Vector2 margin = new(12f * MathF.Max(GUI.Scale, 0.1f));
            Vector2 min = Vector2.Min(a, b) - margin, max = Vector2.Max(a, b) + margin;
            if (mouse.X >= min.X && mouse.X <= max.X && mouse.Y >= min.Y && mouse.Y <= max.Y)
            {
                return -AimAssist.ReleasePull;
            }
        }
        Vector2 mark = cam.WorldToScreen(followed.Solution.IsHit ? followed.AimMarkDisplay : new Vector2(followed.Position.X * 100f, followed.Position.Y * 100f));
        if (followed.Solution.IsHit && AimHud.GuideMarker(cam, weapon, followed, new Rectangle(0, 0, GameMain.GraphicsWidth, GameMain.GraphicsHeight),
                Rendering.Draw.Scale, out _) is { } guide)
        {
            mark = guide; // off screen, the pull is measured from the marker the player sees
        }
        Vector2 away = mouse - mark;
        if (away.LengthSquared() < 1f)
        {
            return 0f;
        }
        away.Normalize();
        return Vector2.Dot(mouse - previous, away) / MathF.Max(GUI.Scale, 0.1f);
    }

    /// <summary>How fast the cursor eases toward the followed target's marker, per second, and the most it moves a tick at 60 fps, pixels.</summary>
    private const float CursorPullRate = 3f, CursorPullMax = 4f;

    private Vector2 pullRemainder;

    /// <summary>
    /// While the aimlock follows a target, the player's cursor (not the barrel, which is steered already) eases gently
    /// toward the target's marker, so it keeps up with the target and is not pulled off it by accident. The player's own
    /// movement always wins; the eased part is taken out of the pull-away measure (see <see cref="PullAway"/>).
    /// </summary>
    private void PullCursor(float deltaTime)
    {
        if (!assist.Steering || suspended || InputGuard.MenuOrUnfocused || !GameMain.WindowActive
            || !scanner.TryGet(assist.TargetId, out Target followed) || !followed.Solution.IsHit)
        {
            pullRemainder = Vector2.Zero;
            return;
        }
        Camera cam = GameMain.GameScreen.Cam;
        var screen = new Rectangle(0, 0, GameMain.GraphicsWidth, GameMain.GraphicsHeight);
        if (AimHud.GuideMarker(cam, weapon, followed, screen, Rendering.Draw.Scale, out _) is not { } marker)
        {
            return;
        }
        Vector2 mouse = PlayerInput.MousePosition;
        Vector2 toward = marker - mouse;
        float distance = toward.Length();
        if (distance < 3f)
        {
            pullRemainder = Vector2.Zero;
            return;
        }
        float step = MathF.Min(distance * MathF.Min(1f, deltaTime * CursorPullRate), CursorPullMax * MathF.Max(GUI.Scale, 0.1f) * deltaTime * 60f);
        Vector2 move = toward / distance * step + pullRemainder;
        var whole = new Point((int)MathF.Round(move.X), (int)MathF.Round(move.Y));
        pullRemainder = move - whole.ToVector2();
        if (whole == Point.Zero)
        {
            return;
        }
        Microsoft.Xna.Framework.Input.Mouse.SetPosition((int)mouse.X + whole.X, (int)mouse.Y + whole.Y);
        lastMouse += whole.ToVector2(); // the ease is not the player's movement
    }

    /// <summary>Interval between predicted-flight rebuilds for the fire-control map, seconds.</summary>
    private const double PathInterval = 0.05;

    /// <summary>Game ticks between path points (a tenth of a second).</summary>
    private const int PathTicksPerPoint = 6;

    /// <summary>
    /// True when the weapon gets the aim guide and the aimlock: a turret, or a handheld firearm (anything that fires a
    /// modelled round or ray: rifles, pistols, harpoon guns, launchers), inside a submarine or in open water. Melee
    /// weapons and tools are not ranged weapons and never get here.
    /// </summary>
    internal bool Guided => hasWeapon && (weapon.Kind == WeaponKind.Turret || weapon.Kind == WeaponKind.Handheld && weapon.ShotKnown);

    /// <summary>The target the aim guide shows where to point at (the followed one, else the barrel's submarine).</summary>
    internal Target? GuideTarget { get; private set; }

    /// <summary>True when the candidate <paramref name="id"/> is within the aimlock's capture radius of the cursor.</summary>
    private bool NearCursor(int id)
    {
        for (int i = 0; i < candidateCount; i++)
        {
            if (candidates[i].Id == id)
            {
                return candidates[i].CursorDistance <= AimAssist.CaptureRadius;
            }
        }
        return false;
    }

    /// <summary>
    /// The target the weapon points nearest (direction first, a little distance), one with a shot first: the guide follows
    /// the weapon, not the cursor. A turret looks at hostile submarines only; a handheld weapon at everything it can shoot
    /// (people, creatures, and submarines in open water).
    /// </summary>
    private Target? BarrelTarget()
    {
        bool turret = weapon.Kind == WeaponKind.Turret;
        float scale = turret ? 2000f : 200f;
        var barrel = new System.Numerics.Vector2(MathF.Cos(weapon.BarrelAngle), MathF.Sin(weapon.BarrelAngle));
        Target? best = null;
        float bestScore = float.MaxValue;
        foreach (Target target in scanner.Targets)
        {
            if (turret && target.Kind != TargetKind.Submarine)
            {
                continue;
            }
            float score = Focus.BarrelScore(barrel, target.Position - weapon.Launcher.Pivot, scale, target.Shootable);
            if (score < bestScore)
            {
                bestScore = score;
                best = target;
            }
        }
        return best;
    }

    /// <summary>
    /// The target in focus (locked, or nearest the cursor with a handheld weapon) losing vitality is a hit: the HUD flashes
    /// its brackets, also on the killing shot (whoever fired, the target took it).
    /// </summary>
    private void NoteHits(double now)
    {
        int focus = assist.TargetId >= 0 ? assist.TargetId : weapon.Kind == WeaponKind.Handheld ? handheldFocus : -1;
        if (!scanner.TryGet(focus, out Target target) || target.Character is not { } character)
        {
            return;
        }
        float vitality = character.Vitality;
        if (vitality < target.LastVitality - 0.01f)
        {
            target.HitAt = now;
        }
        target.LastVitality = vitality;
    }

    private void SolveTargets(double now)
    {
        if (!weapon.ShotKnown)
        {
            foreach (Target target in scanner.Targets)
            {
                TargetScanner.Refresh(target, weapon.PivotDisplay, now, FrameVelocityFor(target));
                target.Solution = AimSolution.Fail(AimStatus.Invalid);
            }
            return;
        }
        int count = scanner.Targets.Count;
        int solved = 0;
        // The target in focus (FocusId) is solved every tick and gets the weak-point choice; the guide's submarine is
        // solved every tick too (it is shown whatever the cursor does).
        int focus = FocusId;
        if (focus != lastFocus)
        {
            // The weak point belongs to the focus: the target that lost it shows its plain lead at once.
            if (scanner.TryGet(lastFocus, out Target previous))
            {
                ClearWeakPoint(previous);
            }
            lastFocus = focus;
        }
        for (int i = 0; i < count; i++)
        {
            Target target = scanner.Targets[(roundRobin + i) % count];
            bool focused = target.Id == focus;
            if (!focused && (solved >= SolvesPerTick || now - target.SolvedAt < UnlockedSolveInterval))
            {
                continue;
            }
            if (!TargetScanner.Refresh(target, weapon.PivotDisplay, now, FrameVelocityFor(target)))
            {
                continue;
            }
            Solve(target, now, focused);
            if (!focused)
            {
                solved++;
            }
        }
        roundRobin = count == 0 ? 0 : (roundRobin + solved) % count;
    }

    private readonly NumVector2[] areaAt = new NumVector2[AreaCap];
    private readonly Target[] areaTargets = new Target[AreaCap];
    private readonly int[] areaMembers = new int[AreaCap];
    private const int AreaCap = 32;

    /// <summary>
    /// The area aim: with a round that strikes an area (an explosive shell, a flak burst) the focus's lead moves to the
    /// point one blast covers the most targets from, the focus still inside it (<see cref="AreaGroup"/>): the group's
    /// centre is solved as one target (its mean position and velocity) and taken when it still holds the focus and more
    /// than one. Every target the blast takes is marked, and the focus keeps the count. A blast that would reach the own
    /// submarine or crew is never chosen (the single lead stays, the HUD warns).
    /// </summary>
    private void PlanArea()
    {
        HasArea = false;
        foreach (Target target in scanner.Targets)
        {
            target.InArea = false;
            target.AreaCount = 0;
        }
        float radius = MathF.Max(weapon.BlastRadius, weapon.BurstReach);
        int focusId = FocusId;
        if (!hasWeapon || !Guided || radius < 0.5f || !scanner.TryGet(focusId, out Target focus) || !focus.Solution.IsHit)
        {
            return;
        }
        int count = 0, focusIndex = -1;
        foreach (Target target in scanner.Targets)
        {
            if (count == AreaCap || target.Kind == TargetKind.Submarine && target != focus)
            {
                continue;
            }
            if (target == focus)
            {
                focusIndex = count;
            }
            areaTargets[count] = target;
            areaAt[count++] = target.Position + target.Velocity * focus.Solution.FlightTime;
        }
        if (focusIndex < 0)
        {
            return;
        }
        int members = AreaGroup.Gather(areaAt.AsSpan(0, count), focusIndex, radius * 0.9f, areaMembers, out _);
        if (members >= 2 && focus.Kind != TargetKind.Submarine)
        {
            NumVector2 position = NumVector2.Zero, velocity = NumVector2.Zero;
            for (int k = 0; k < members; k++)
            {
                position += areaTargets[areaMembers[k]].Position;
                velocity += areaTargets[areaMembers[k]].Velocity;
            }
            var group = new TargetMotion(position / members, velocity / members, NumVector2.Zero);
            AimSolution plan = InterceptSolver.Solve(new AimRequest(weapon.Launcher, weapon.Shot, group, latencySeconds + CommandDelaySeconds,
                weapon.ReachSeconds, weapon.SubmergedFraction, WarmFlightTime: focus.Solution.FlightTime, BurstReach: weapon.BurstReach,
                Medium: MediumToward(group.Position)));
            if (plan.IsHit && NumVector2.Distance(focus.Position + focus.Velocity * plan.FlightTime, plan.Impact) <= radius * 0.95f
                && !BlastReachesOwn(plan.Impact))
            {
                focus.Solution = plan;
                // The same pace as any locked target's check: long casts, a few times a second is enough.
                if (Timing.TotalTime - focus.BlockCheckedAt >= LockedBlockInterval)
                {
                    focus.BlockCheckedAt = Timing.TotalTime;
                    focus.Blocked = IsBlocked(focus, plan);
                }
            }
        }
        // Who the focus's blast takes, where they will be when it goes off.
        HasArea = true;
        AreaImpact = new Vector2(focus.Solution.Impact.X * 100f, focus.Solution.Impact.Y * 100f);
        AreaRadius = radius * 100f;
        AreaDanger = BlastReachesOwn(focus.Solution.Impact);
        float time = focus.Solution.FlightTime;
        foreach (Target target in scanner.Targets)
        {
            if (target.Kind != TargetKind.Submarine && NumVector2.Distance(target.Position + target.Velocity * time, focus.Solution.Impact) <= radius)
            {
                target.InArea = true;
                focus.AreaCount++;
            }
        }
    }

    /// <summary>The focus's blast this tick: where (world display units), how far, and whether it reaches the own submarine or crew.</summary>
    internal bool HasArea { get; private set; }
    internal Vector2 AreaImpact { get; private set; }
    internal float AreaRadius { get; private set; }
    internal bool AreaDanger { get; private set; }
    internal int AreaCount => scanner.TryGet(FocusId, out Target focus) ? focus.AreaCount : 0;

    /// <summary>
    /// The target in focus: the locked one; else the fire-control picture's guide (at a turret, or a flying round's weapon
    /// in open water); else, with a handheld weapon, the one nearest the cursor.
    /// </summary>
    private int FocusId => assist.TargetId >= 0 ? assist.TargetId
        : GuideTarget?.Id ?? (weapon.Kind == WeaponKind.Handheld ? handheldFocus : -1);

    /// <summary>True when a blast at <paramref name="impact"/> (sim) would reach the own submarine or a crew member outside it.</summary>
    internal bool BlastReachesOwn(NumVector2 impact)
    {
        float reach = MathF.Max(weapon.DangerRadius, MathF.Max(weapon.BlastRadius, weapon.BurstReach)) * 100f;
        if (reach <= 0f)
        {
            return false;
        }
        Vector2 at = new(impact.X * 100f, impact.Y * 100f);
        if (weapon.Item.Submarine is { } own)
        {
            Rectangle borders = own.Borders;
            Vector2 min = own.WorldPosition + new Vector2(borders.X, borders.Y - borders.Height);
            Vector2 max = min + new Vector2(borders.Width, borders.Height);
            if (Vector2.Distance(Vector2.Clamp(at, min, max), at) <= reach)
            {
                return true;
            }
        }
        Character? me = Character.Controlled;
        foreach (Character crew in Character.CharacterList)
        {
            if (me is not null && !crew.IsDead && crew.Submarine is null && (crew == me || crew.TeamID == me.TeamID)
                && Vector2.Distance(crew.WorldPosition, at) <= reach)
            {
                return true;
            }
        }
        return false;
    }

    private void Solve(Target target, double now, bool focused)
    {
        AimSolution previous = target.Solution;
        TargetMotion motion = target.CurrentMotion;
        var request = new AimRequest(weapon.Launcher, weapon.Shot, motion, latencySeconds + CommandDelaySeconds,
            weapon.ReachSeconds, weapon.SubmergedFraction, WarmFlightTime: previous.IsHit ? previous.FlightTime : -1f, BurstReach: weapon.BurstReach,
            Medium: MediumToward(motion.Position));
        AimSolution solution = InterceptSolver.Solve(request);
        target.Solution = solution;
        target.SolvedAt = now;
        bool held = weapon.Kind == WeaponKind.Handheld;
        target.CursorOrigin = held ? weapon.AimSourceDisplay : null;
        target.CursorTurn = held ? weapon.AimTurn : 0f;

        target.Lead.Observe(solution, now, weapon.Dynamics.MaxSpeed);
        if (focused)
        {
            ChooseWeakPoint(target, solution, now);
        }
        else if (target.WeakLimb >= 0)
        {
            ClearWeakPoint(target);
        }

        if (solution.IsHit && now - target.BlockCheckedAt >= (focused ? LockedBlockInterval : OtherBlockInterval))
        {
            target.BlockCheckedAt = now;
            target.Blocked = IsBlocked(target, solution) && !InSightElsewhere(target, solution, focused, now);
            target.OwnHull &= target.Blocked;
        }
    }

    /// <summary>
    /// The medium a round flies in toward <paramref name="point"/> (world sim units): the muzzle's for the whole flight,
    /// unless a held weapon's line there passes between water and air (through a breach, into a flooded room), where the
    /// solver flies the round through both (<see cref="RoundMedium"/>).
    /// </summary>
    private Func<NumVector2, float>? MediumToward(NumVector2 point) =>
        weapon.Kind == WeaponKind.Handheld && !weapon.Shot.Hitscan && medium.Varies(weapon.Launcher.Pivot, point) ? medium.At : null;

    /// <summary>
    /// Picks where on the focused creature the lead aims (docs/03-aim-model.md §10): the point across its body where the
    /// weapon's real spread at this distance (the user's skill included) lands the most damage, misses costing extra (see
    /// <see cref="WeakPointSelector"/>), among the parts a round reaches (<see cref="InSight"/>): a hidden head gives way
    /// to whatever shows. The scanner follows that point on its part from the next tick, a hand weapon already on the body
    /// easing over to it when the way there is clear (<see cref="AimGlide"/>); with nothing in sight the aim stays on the
    /// body's centre and the selector holds no choice.
    /// </summary>
    private void ChooseWeakPoint(Target target, in AimSolution solution, double now)
    {
        if (now - target.WeakPointAt < WeakPointInterval || now < target.WeakPointHeldUntil)
        {
            return;
        }
        target.WeakPointAt = now;
        NumVector2 path = solution.Impact - solution.Muzzle;
        if (!solution.IsHit && target.WeakLimb >= 0)
        {
            // The weak part is out of reach: back to the body, and no new choice for a while, or the aim would flip
            // between a reachable body and an unreachable part every solve.
            ClearWeakPoint(target);
            target.WeakPointHeldUntil = now + WeakPointRetrySeconds;
            return;
        }
        if (target.Character is not { } character || !solution.IsHit || path.LengthSquared() < 1e-6f)
        {
            ClearWeakPoint(target);
            return;
        }
        Limb[] limbs = character.AnimController.Limbs;
        int main = Array.IndexOf(limbs, character.AnimController.MainLimb);
        NumVector2 shot = NumVector2.Normalize(path);
        ReadOnlySpan<BodyPart> parts = weapon.Attack is { } attack ? weakPoints.Read(character, attack, shot) : [];
        if (parts.IsEmpty)
        {
            parts = weakPoints.Shapes(character); // no part weaker (a blast, a beam): where rounds land and what shows still count
        }
        Scatter scatter = Scatter.At(path.Length(), weapon.LauncherSpread, weapon.RoundSpread, solution.FlightTime, target.Velocity.Length());
        AimChoice before = target.WeakPoint.Current;
        (sightTarget, sightStart, sightLead) = (target, new Vector2(solution.Muzzle.X, solution.Muzzle.Y), solution.Impact - target.Position);
        inSight ??= InSight;
        AimChoice choice = target.WeakPoint.Choose(parts, path, scatter, main, inSight);
        sightTarget = null;
        if (choice.Part < 0 || choice.Part >= limbs.Length || target.WeakPoint.Current.Part < 0)
        {
            ClearWeakPoint(target);
            return;
        }
        SetWeakLimb(target, choice.Part);
        if (before.Part != choice.Part || MathF.Sqrt((choice.Offset - before.Offset) * (choice.Offset - before.Offset)
                + (choice.Depth - before.Depth) * (choice.Depth - before.Depth)) > WeakPointJump)
        {
            if (before.Part >= 0 && choice.Glides && weapon.Kind == WeaponKind.Handheld && target.WeakOffsetLimb == before.Part)
            {
                // Already on the body, a better point there and every round on the way would still strike it in sight: the
                // point steps at once and a hand weapon's aim eases over from where it is (AimGlide), also from a move
                // still under way.
                target.WeakOffsetLimb = -1;
                target.GlideNext = true;
            }
            else
            {
                // A turret, a first point, the point held gone out of sight, a gap or something in the way between: the
                // new point is taken at once.
                Step(target);
            }
        }
        // To where a round aimed there meets the body (across the shot and along it), riding with the part.
        target.WeakShift = (new Vector2(-shot.Y, shot.X) * choice.Offset + new Vector2(shot.X, shot.Y) * choice.Depth) * 100f;
        target.HitChance = choice.HitChance;
        target.WeakIsHead = limbs[choice.Part] is { type: LimbType.Head };
    }

    private static void ClearWeakPoint(Target target)
    {
        SetWeakLimb(target, -1);
        target.WeakShift = Vector2.Zero;
        target.HitChance = 0f;
        target.WeakIsHead = false;
        target.Glide.Stop();
        target.GlideNext = false;
        target.WeakPoint.Reset();
    }

    /// <summary>The aim takes its new point at once: a step, not motion (the lead's rate is learnt again from it).</summary>
    private static void Step(Target target)
    {
        target.WeakOffsetLimb = -1;
        target.Glide.Stop();
        target.GlideNext = false;
        target.Lead.Reset();
    }

    /// <summary>A new aim point is a step, not motion: the lead's rate is learnt again from it.</summary>
    private static void SetWeakLimb(Target target, int limb)
    {
        if (limb != target.WeakLimb)
        {
            target.WeakLimb = limb;
            target.Lead.Reset();
        }
    }

    /// <summary>How far an instant ray's line is cast, sim units, and the longest flight a falling round's line follows, seconds.</summary>
    private const float HandRayMetres = 120f, HandHorizonSeconds = 3f;

    /// <summary>Game ticks between the points of a falling round's line.</summary>
    private const int HandTicksPerPoint = 3;

    private void BuildCandidates()
    {
        IReadOnlyList<Target> targets = scanner.Targets;
        if (candidates.Length < targets.Count)
        {
            candidates = new LockCandidate[Math.Max(targets.Count, candidates.Length * 2)];
        }
        Camera cam = GameMain.GameScreen.Cam;
        Vector2 mouse = PlayerInput.MousePosition;
        Vector2 cursorWorld = cam.ScreenToWorld(mouse);
        float cursorAngle = MathF.Atan2(cursorWorld.Y - weapon.PivotDisplay.Y, cursorWorld.X - weapon.PivotDisplay.X);
        float uiScale = MathF.Max(GUI.Scale, 0.1f);
        candidateCount = 0;
        int previousFocus = handheldFocus;
        float previousDistance = float.MaxValue;
        handheldFocus = -1;
        float nearest = float.MaxValue;
        var screen = new Rectangle(0, 0, GameMain.GraphicsWidth, GameMain.GraphicsHeight);
        foreach (Target target in targets)
        {
            Vector2 world = new(target.Position.X * 100f, target.Position.Y * 100f);
            Vector2 mark = target.Solution.IsHit ? target.AimMarkDisplay : world;
            float screenDistance = MathF.Min(Vector2.Distance(cam.WorldToScreen(world), mouse), Vector2.Distance(cam.WorldToScreen(mark), mouse)) / uiScale;
            // A target off screen is taken from its guide marker (the lead brought onto the screen along the launch ray),
            // and its direction is the launch angle: the aimlock reaches anything a shot reaches, seen or not.
            if (Guided && target.Solution.IsHit
                && AimHud.GuideMarker(cam, weapon, target, screen, Rendering.Draw.Scale, out _) is { } guide)
            {
                screenDistance = MathF.Min(screenDistance, Vector2.Distance(guide, mouse) / uiScale);
            }
            float targetAngle = Guided && target.Solution.IsHit
                ? target.Solution.Angle
                : MathF.Atan2(world.Y - weapon.PivotDisplay.Y, world.X - weapon.PivotDisplay.X);
            float cursorDelta = Angle.Delta(cursorAngle, targetAngle);
            if (weapon.Kind == WeaponKind.Handheld && target.Character is not null)
            {
                // A person or creature close by fills a wide angle: the whole body counts, not just the aimed part. Distance
                // and angle are measured to the body's point nearest the cursor (zero with the cursor on the body), so a
                // cursor on the chest, the legs or just above the head takes it; the aim then goes to the head or best part.
                Vector2 a = cam.WorldToScreen(target.BoundsMin), b = cam.WorldToScreen(target.BoundsMax);
                Vector2 onBody = Vector2.Clamp(mouse, Vector2.Min(a, b), Vector2.Max(a, b));
                screenDistance = MathF.Min(screenDistance, Vector2.Distance(onBody, mouse) / uiScale);
                Vector2 onBodyWorld = cam.ScreenToWorld(onBody);
                float bodyDelta = Angle.Delta(cursorAngle, MathF.Atan2(onBodyWorld.Y - weapon.PivotDisplay.Y, onBodyWorld.X - weapon.PivotDisplay.X));
                if (MathF.Abs(bodyDelta) < MathF.Abs(cursorDelta))
                {
                    cursorDelta = bodyDelta;
                }
            }
            candidates[candidateCount++] = new LockCandidate(target.Id, screenDistance, cursorDelta, target.Shootable);
            if (weapon.Kind == WeaponKind.Handheld && screenDistance < nearest)
            {
                nearest = screenDistance;
                handheldFocus = target.Id;
            }
            if (target.Id == previousFocus)
            {
                previousDistance = screenDistance;
            }
        }
        // The focus moves only to a clearly nearer target, so two targets at a similar distance do not trade it every tick.
        if (weapon.Kind == WeaponKind.Handheld && previousDistance < float.MaxValue && Focus.Keeps(previousDistance, nearest))
        {
            handheldFocus = previousFocus;
        }
    }

    /// <summary>
    /// The motion of the physics space a round flies most of its way to <paramref name="target"/> in, sim units: the
    /// shooter's (none for a turret's). A round passing from one space to another keeps its speed and only its position is
    /// moved (<c>Item.UpdateTransform</c>), so a handheld weapon's round to someone across a hull (<see cref="ThroughBreach"/>)
    /// flies at its launch speed in open water, the long stretch between two hulls: none, unless the two submarines are
    /// docked (they move together, the round never leaves them).
    /// </summary>
    private Vector2 FrameVelocityFor(Target target) =>
        weapon.Kind == WeaponKind.Handheld && target.Entity is Character { Submarine: var space } && space != weapon.Frame
            && !(space is not null && weapon.Frame is not null && weapon.Frame.DockedTo.Contains(space))
            ? Vector2.Zero
            : new Vector2(weapon.FrameVelocity.X, weapon.FrameVelocity.Y);

    /// <summary>Character.UpdateLocalCursor postfix: replaces the aim with the lock's command while the lock steers.</summary>
    public void AfterLocalCursor(Character character)
    {
        if (character != Character.Controlled || !hasWeapon)
        {
            return;
        }
        if (weapon.Kind == WeaponKind.Handheld)
        {
            if (Guided && !suspended && assist.Steering && scanner.TryGet(assist.TargetId, out Target aimed) && aimed.Solution.IsHit)
            {
                AimHeldWeapon(character, aimed.Solution.Angle);
            }
            return;
        }
        if (weapon.Kind != WeaponKind.Turret)
        {
            return;
        }
        double now = Timing.TotalTime;
        if (now == commandTime)
        {
            // The game calls UpdateLocalCursor twice per tick; the command is computed once and re-applied.
            character.CursorPosition = commandCursor;
            return;
        }
        Turret turret = weapon.Turret;
        float playerNative = PlayerNativeAngle(character);
        if (suspended || !assist.Steering || !scanner.TryGet(assist.TargetId, out Target target))
        {
            pendingNative = playerNative;
            pendingValid = true;
            commandTime = double.NaN;
            return;
        }
        var barrel = new BarrelState(turret.BarrelRotation, WeaponProbe.AngularVelocityOf(turret));
        TurretDynamics dynamics = weapon.Dynamics;
        BarrelState predicted = pendingValid ? BarrelController.Predict(dynamics, barrel, [pendingNative]) : barrel;
        Vector2 targetDisplay = new(target.Position.X * 100f, target.Position.Y * 100f);
        Barohaka.Core.Aim.Steering steering = SteeringReference.Choose(target.Solution, target.Lead.Rate, (float)(now - target.SolvedAt) + CommandDelaySeconds,
            new System.Numerics.Vector2(weapon.PivotDisplay.X, weapon.PivotDisplay.Y), new System.Numerics.Vector2(targetDisplay.X, targetDisplay.Y),
            weapon.Launcher.Arc, -predicted.Rotation);
        float worldAngle = steering.Angle, rate = steering.Rate;
        float command = BarrelController.Command(dynamics, predicted, -worldAngle, -rate);

        // On the target, not just in its direction: the cursor sits on it.
        SetCommand(character, command, MathF.Max(CommandCursorDistance, Vector2.Distance(weapon.PivotDisplay, targetDisplay)), now);
    }

    /// <summary>Distance of a held weapon's synthetic cursor from the aim source, display units: far, so the aim source's own
    /// small moves within the tick leave its direction as sent (in multiplayer only that direction is sent).</summary>
    private const float HeldCursorDistance = 3000f;

    /// <summary>How far from the aim source the server rebuilds a player's cursor along the angle sent, display units (<c>Character</c> input).</summary>
    private const float ServerCursorDistance = 500f;

    /// <summary>
    /// Points a held weapon so its next round leaves at <paramref name="launchAngle"/> (docs/03-aim-model.md §8). The game
    /// turns the weapon toward the cursor's direction from the character's aim source (not from the muzzle), plus the
    /// weapon's own turn (<see cref="WeaponProbe.AimTurnOf"/>), easing toward it after the physics step, and the next
    /// round leaves along that eased rotation (<see cref="HeldAim"/>): the cursor is put on the direction that brings the
    /// barrel onto the angle in that one step, from where the aim source will be then. In multiplayer the server rebuilds
    /// the cursor 5 m along the angle sent from where the aim source was before its physics step, and turns the weapon from
    /// where it is after: the angle sent is the one whose rebuilt cursor lies on the wanted direction from there.
    /// </summary>
    private void AimHeldWeapon(Character character, float launchAngle)
    {
        // The cursor hook runs before the next update reads the weapon again: in multiplayer the game may have removed it
        // in between (its body gone).
        if (weapon.Item.Removed || weapon.Item.body is not { } body)
        {
            return;
        }
        AnimController anim = character.AnimController;
        float turn = WeaponProbe.AimTurnOf(character, weapon.Item);
        // Aiming at someone overhead, the character keeps the way it faces until the direction leans clearly to the other
        // side: the game turns it to face the cursor, the weapon then changes hands and the solution with it.
        int facing = anim.Dir < 0f ? -1 : 1;
        bool keepFacing = HeldAim.KeepsFacing(launchAngle - turn, facing);
        // The item's rotation faces the other way while it is flipped: the launch angle is its rotation less π. When the
        // character turns, the game sets the rotation outright: no lead then.
        float flip = body.Dir < 0f ? MathF.PI : 0f;
        float rotation = keepFacing ? HeldAim.Target(body.Rotation, launchAngle + flip, HeldAim.Gain((float)Timing.Step)) - flip : launchAngle;
        float angle = rotation - turn;
        Vector2 step = anim.Collider.LinearVelocity * ((float)Timing.Step * 100f);
        Vector2 source = anim.AimSourceWorldPos + step;
        if (GameMain.Client is not null)
        {
            // From the source before the step: |step + t·d| = 5 m along the wanted direction d from the source after it.
            var wanted = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            float along = Vector2.Dot(step, wanted);
            float reach = along * along - step.LengthSquared() + ServerCursorDistance * ServerCursorDistance;
            if (reach > 0f)
            {
                Vector2 sent = step + wanted * (MathF.Sqrt(reach) - along);
                angle = MathF.Atan2(sent.Y, sent.X);
            }
        }
        // The game reads the facing from the cursor against the collider, where the source will be after the step.
        float sourceOffset = anim.AimSourcePos.X + step.X - anim.Collider.Position.X;
        float distance = HeldAim.CursorReach(angle, facing, keepFacing, sourceOffset, HeldCursorDistance);
        Vector2 point = source + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * distance;
        character.CursorPosition = character.Submarine is null ? point : point - character.Submarine.Position;
    }

    /// <summary>Points the character's aim along the turret-convention angle <paramref name="native"/> from the pivot.</summary>
    private void SetCommand(Character character, float native, float distance, double now)
    {
        float angle = -native;
        Vector2 cursorWorld = weapon.PivotDisplay + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * distance;
        commandCursor = character.Submarine is null ? cursorWorld : cursorWorld - character.Submarine.Position;
        character.CursorPosition = commandCursor;
        commandTime = now;
        pendingNative = native;
        pendingValid = true;
    }

    /// <summary>The turret-convention angle the player's own cursor asks for (what the game would command without the lock).</summary>
    private float PlayerNativeAngle(Character character)
    {
        Vector2 cursor = character.CursorWorldPosition - weapon.PivotDisplay;
        return -MathF.Atan2(cursor.Y, cursor.X);
    }

    public void DrawHud(SpriteBatch spriteBatch, Camera cam)
    {
        if (hasWeapon && context.Settings.Current.Aim.Predict)
        {
            hud.Render(spriteBatch, cam, this);
        }
        if (Guided)
        {
            hud.RenderLockState(spriteBatch, this);
        }
    }

    /// <summary>
    /// Lets the camera zoom farther out while operating a turret: the farthest view (cursor at the screen edge) becomes
    /// the chosen factor wider than the game's own (<see cref="TurretZoom"/>). Requested from the shared
    /// <see cref="ZoomLimit"/>: the limit and the camera offset.
    /// </summary>
    private void ApplyZoom(bool atTurret)
    {
        AimSettings aim = context.Settings.Current.Aim;
        float gameOffset = context.ZoomLimit.GameOffset;
        if (atTurret && aim.WeaponZoom > 1f && gameOffset > 0f)
        {
            // The game's offset carries the turret's upgrades: the farthest view is the factor over the turret's own.
            Camera cam = GameMain.GameScreen.Cam;
            context.ZoomLimit.Request(Name, TurretZoom.Limit(cam.DefaultZoom, context.ZoomLimit.GameValue(cam), gameOffset, aim.WeaponZoom));
            context.ZoomLimit.RequestOffset(TurretZoom.FullOffset);
        }
        else
        {
            context.ZoomLimit.Release(Name);
            context.ZoomLimit.RequestOffset(0f);
        }
        // A hand weapon being aimed: the game's aim offset for it (scopes included) times the factor, so its reach grows
        // over what the weapon already gives (a raised floor would grow a pistol's far more than a scoped rifle's).
        context.ZoomLimit.RequestOffsetScale(atTurret ? 1f : aim.HandZoom);
    }

    private void RestoreZoom()
    {
        context.ZoomLimit.Release(Name);
        context.ZoomLimit.RequestOffset(0f);
        context.ZoomLimit.RequestOffsetScale(1f);
    }

    private float MeasureLatency()
    {
        if (GameMain.Client is null)
        {
            return 0f;
        }
        return GameMain.Client.Ping.TryUnwrap(out int milliseconds) ? Math.Clamp(milliseconds, 0, 1000) / 1000f : 0f;
    }
}
