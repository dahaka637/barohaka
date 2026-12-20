using Barohaka.Platform.Bindings;
using Barohaka.Client.Features.Aim.Hud;
using Barohaka.Client.Platform;
using Barohaka.Client.Platform.Bindings;
using Barohaka.Client.Platform.Input;
using Barohaka.Client.World.Contacts;
using Barohaka.World.Contacts;
using Barohaka.World.Weapon;
using Barohaka.Core.Aim;
using Barohaka.Core.Runtime;
using Barohaka.Core.Settings;
using Barohaka.Core.Targeting;
using Barohaka.Gunnery;
using Barotrauma;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Aim;

/// <summary>
/// The aim (docs/03, design §6.7.1): every tick it reads the weapon, finds and solves the contacts, plans the area aim,
/// measures the lock's candidates from the cursor, runs the lock (only with smart vision on, A14) and picks the guide's
/// target; at the cursor hook it steers. Runs only with the visor on.
/// </summary>
internal sealed class AimFeature : Feature, ITicked, ICursorDriver, IHudDrawer
{
    private readonly AimState aim;
    private readonly WeakPoints weakPoints;
    private readonly AimSolving solving;
    private readonly AimSelection selection;
    private readonly AimSteering steering;
    private readonly AimPaths paths;
    private readonly AimWords words;
    private readonly ContactMarks contactMarks;
    private readonly GuideMarks guideMarks;
    private readonly LockReadout lockReadout;
    private readonly BarrelLine barrelLine;
    private readonly Predicate<Character> throughBreach;
    private WeaponKind readKind;
    private Submarine? readFrame;
    private Item? readItem;

    public AimFeature(ClientContext context)
    {
        aim = new AimState(context);
        weakPoints = new WeakPoints(aim.Control);
        solving = new AimSolving(aim, new ContactSolver(aim.Control, weakPoints));
        selection = new AimSelection(aim);
        steering = new AimSteering(aim);
        paths = new AimPaths(aim, solving);
        words = new AimWords(context.Texts);
        contactMarks = new ContactMarks(words);
        guideMarks = new GuideMarks(words);
        lockReadout = new LockReadout(words, context);
        barrelLine = new BarrelLine(words);
        throughBreach = weakPoints.ThroughBreach;
    }

    public override string Name => "aim";

    public override bool IsWanted(ModSettings settings) => true;

    protected internal override void OnEnable() => WeaponBindings.Verify();

    protected internal override void OnDisable()
    {
        steering.RestoreZoom();
        aim.Assist.TurnOff();
        AimPublishing.Unpublish(aim.Context.Aim);
    }

    /// <summary>Paused by its breaker: the camera's zoom back and nothing left published (the map would stay at a turret).</summary>
    protected internal override void OnPaused()
    {
        steering.RestoreZoom();
        AimPublishing.Unpublish(aim.Context.Aim);
    }

    protected internal override void OnRoundChanged()
    {
        // A lock left waiting keeps waiting (it resumes by itself), as in the 2.0.x; only the round's targets go.
        aim.AssistWasOn |= aim.Assist.Active;
        aim.Reset();
        steering.Reset();
        steering.RestoreZoom();
        aim.Assist.TurnOff();
        AimPublishing.Unpublish(aim.Context.Aim);
    }

    public void AfterCursor(Character character) => steering.AfterCursor(character);

    /// <summary>The HUD's plan: the readouts reserve their boxes, the contacts near the cursor ask for their labels.</summary>
    public void Plan(HudFrame hud)
    {
        AimFrame frame = aim.Context.Aim;
        if (!frame.HasWeapon)
        {
            return;
        }
        words.Refresh();
        AimSettings settings = aim.Context.Settings.Aim;
        lockReadout.Plan(frame, hud, settings.Predict);
        if (settings.Predict)
        {
            barrelLine.Plan(frame, hud, settings.ShowTrajectory);
            guideMarks.Plan(frame, hud);
            contactMarks.Plan(frame, hud);
        }
    }

    /// <summary>The HUD, from the published frame: the line of fire under the contacts, the guide over them, the words last.</summary>
    public void Draw(SpriteBatch sb, HudFrame hud)
    {
        if (aim.Context.SmartVisionOn && Character.Controlled is { } me)
        {
            CrosshairOutline.Draw(sb, me, hud.Scale); // under the game's crosshair, which it draws after this pass
        }
        AimFrame frame = aim.Context.Aim;
        if (!frame.HasWeapon)
        {
            return;
        }
        AimSettings settings = aim.Context.Settings.Aim;
        if (settings.Predict)
        {
            barrelLine.Draw(sb, frame, hud, settings.ShowTrajectory);
            contactMarks.Draw(sb, frame, hud, settings.Brackets);
            guideMarks.Draw(sb, frame, hud);
        }
        lockReadout.Draw(sb, frame, hud, settings.Predict);
    }

    public void Tick(ClientContext context, float deltaTime)
    {
        double now = Timing.TotalTime;
        Character? me = Character.Controlled;
        if (me is null || me.IsDead || me.IsIncapacitated || !aim.Reader.TryRead(me, out WeaponState weapon))
        {
            Away(me, now);
            return;
        }
        aim.Pause.Back();
        aim.Weapon = weapon;
        aim.HasWeapon = true;
        if (weapon.Kind != readKind || weapon.Frame != readFrame || weapon.Item != readItem)
        {
            // Targets valid for one weapon are not for the other (an intruder is no turret target).
            aim.Contacts.Clear();
            if (aim.Assist.Active)
            {
                aim.Assist.TurnOff();
                aim.AssistWasOn = true;
            }
            (readKind, readFrame, readItem) = (weapon.Kind, weapon.Frame, weapon.Item);
            steering.Reset();
        }
        steering.ApplyZoom(weapon.Kind == WeaponKind.Turret);
        aim.Suspended = InputGuard.MenuOrUnfocused || context.Keys.WindowOpen;
        aim.LatencySeconds = GameMain.Client?.Ping.TryUnwrap(out int ping) == true ? Math.Clamp(ping, 0, 1000) / 1000f : 0f;

        aim.Contacts.Filter = context.Settings.Aim.Targets;
        aim.Contacts.SightOnly = context.Settings.Aim.Reach == PredictionReach.Sight;
        // Firing at the followed target keeps it through a knock-down (the critical stage) until it is dead.
        aim.Contacts.KeepWhileDown = me.IsKeyDown(InputType.Shoot) ? aim.Assist.TargetId : -1;
        aim.Contacts.Update(me, weapon, now, throughBreach);
        var (blast, danger) = weapon.Round.IsEmpty ? (0f, 0f) : aim.Reader.Rounds.Blast(weapon.Round);
        aim.Weapon = weapon with { BlastRadius = blast, DangerRadius = danger };
        solving.SolveContacts(me, now);
        solving.PlanArea(me, now);
        float drawScale = GUI.Scale * context.Settings.Hud.Scale;
        selection.BuildCandidates(GUI.Scale, drawScale);
        selection.NoteHits(now);
        Lock(context, me, now);
        // The guide belongs to the fire-control picture: at a turret, or a flying round's weapon in open water.
        bool picture = weapon.Kind == WeaponKind.Turret || weapon.Frame is null && weapon.ShotKnown && !weapon.Shot.Hitscan;
        aim.Guide = picture ? selection.ChooseGuide(me, now) : null;
        paths.BuildPath(me, context.Aim.Path, now);
        paths.BuildHand(me, context.Aim.Hand, context.Settings.Aim.Laser.Shows(context.SmartVisionOn));
        AimPublishing.Publish(aim, context.Aim, context.SmartVisionOn);
    }

    /// <summary>The lock's key and its update; the mode waits while it cannot work and resumes by itself.</summary>
    private void Lock(ClientContext context, Character me, double now)
    {
        AimSettings settings = context.Settings.Aim;
        bool pressed = context.Keys.Pressed(KeyBindings.Lock);
        bool usable = aim.Guided; // the visor worn is enough: this feature runs only then
        bool toggle = pressed && !settings.LockAlwaysOn && !aim.Suspended && usable;
        aim.Assist.CaptureRadius = aim.Weapon.Kind == WeaponKind.Turret ? settings.TurretLockRadius : settings.LockRadius;
        // The mouse in reference pixels, as the candidates measure it: its movement is the player's hand.
        Microsoft.Xna.Framework.Vector2 mouse = PlayerInput.MousePosition / MathF.Max(GUI.Scale, 0.1f);
        var cursor = new System.Numerics.Vector2(mouse.X, mouse.Y);
        ReadOnlySpan<LockCandidate> candidates = aim.Candidates.AsSpan(0, aim.CandidateCount);
        int shown = aim.Guide?.Id ?? aim.HandheldFocus; // inside a submarine a held weapon has no picture: its focus is what the player sees
        if (AimRules.Resumes(usable, aim.AssistWasOn, settings.LockAlwaysOn, aim.Assist.Active))
        {
            aim.Assist.Update(true, candidates, now, shown: shown, cursor: cursor); // resuming is no new take: no acquisition shown, as in the 2.0.x
            aim.AssistWasOn = false;
        }
        int followed = aim.Assist.TargetId;
        AssistEvent lockEvent = aim.Assist.Update(toggle, candidates, now, me.IsKeyDown(InputType.Shoot) || aim.Suspended, shown, cursor);
        context.Aim.Note(lockEvent, now);
        if (lockEvent == AssistEvent.Released)
        {
            (aim.Released, aim.ReleasedAt) = (followed, now); // passed over by the suggestion for a moment
        }
        if (!usable && aim.Assist.Active)
        {
            aim.Assist.TurnOff();
            aim.AssistWasOn = true;
        }
    }

    /// <summary>Away from the weapon: the target goes only once the gap outlasts the grace (mid-burst the weapon reads as gone).</summary>
    private void Away(Character? me, double now)
    {
        if (aim.Assist.Active && aim.Pause.Away(now, alive: me is { IsDead: false }))
        {
            aim.Assist.TurnOff();
            aim.AssistWasOn = true;
        }
        aim.HasWeapon = false;
        aim.Guide = null;
        aim.CandidateCount = 0;
        AimPublishing.Unpublish(aim.Context.Aim);
        steering.Reset();
        steering.RestoreZoom();
    }

}
