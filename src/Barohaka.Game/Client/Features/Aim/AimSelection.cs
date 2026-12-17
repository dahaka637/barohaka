using Barohaka.Client.World.Contacts;
using Barohaka.World.Contacts;
using Barohaka.Core.Aim;
using Barohaka.Core.Mathematics;
using Barohaka.Core.Targeting;
using Barotrauma;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.Features.Aim;

/// <summary>
/// Which target the lock may take and which the guide shows: the candidates measured from the cursor to the path from each
/// target's body to its lead mark, also to its marker off screen (GuideMarker, the HUD's own rule) and, with a hand weapon,
/// to the body's box; the cursor's target with a margin (Focus.Cursor); else the suggestion by cost (Focus.Suggest); else
/// the nearest. A hit on the focus is noted for the HUD's flash.
/// </summary>
internal sealed class AimSelection(AimState aim)
{
    /// <summary>The screen's margin the guide's marker keeps inside, reference pixels.</summary>
    public const float GuideInset = 80f;

    private Prospect[] prospects = new Prospect[16];
    private (int Id, float Score)[] scores = new (int, float)[16];

    /// <summary>The lock's candidates: distance on screen and angle from the weapon between the cursor and each target.</summary>
    /// <param name="uiScale">The game's UI scale: distances are in 1080p reference pixels.</param>
    /// <param name="drawScale">The HUD's scale (the game's UI scale times the marks' size): the marker's safe area, as the HUD draws it.</param>
    public void BuildCandidates(float uiScale, float drawScale)
    {
        List<Contact> contacts = aim.Contacts.Contacts;
        if (aim.Candidates.Length < contacts.Count)
        {
            aim.Candidates = new LockCandidate[Math.Max(contacts.Count, aim.Candidates.Length * 2)];
        }
        if (scores.Length < contacts.Count)
        {
            scores = new (int, float)[Math.Max(contacts.Count, scores.Length * 2)];
        }
        Camera cam = GameMain.GameScreen.Cam;
        Vector2 mouse = PlayerInput.MousePosition;
        Vector2 cursorWorld = cam.ScreenToWorld(mouse);
        Vector2 pivot = aim.Weapon.PivotDisplay;
        float cursorAngle = MathF.Atan2(cursorWorld.Y - pivot.Y, cursorWorld.X - pivot.X);
        float scale = MathF.Max(uiScale, 0.1f);
        aim.CandidateCount = 0;
        int count = 0;
        foreach (Contact contact in contacts)
        {
            Vector2 world = new(contact.Position.X * 100f, contact.Position.Y * 100f);
            Vector2 mark = contact.Solution.IsHit ? contact.AimMarkDisplay : world;
            // To the path from the body to the lead mark: aiming where the prediction says is aiming at it, and so is the body.
            Vector2 body = cam.WorldToScreen(world), lead = cam.WorldToScreen(mark);
            float distance = Vectors.DistanceToSegment(new NumVector2(mouse.X, mouse.Y), new NumVector2(body.X, body.Y), new NumVector2(lead.X, lead.Y));
            if (aim.Guided && contact.Solution.IsHit && Marker(cam, contact, drawScale) is { } guide)
            {
                // A target off screen is taken from its marker: the lock reaches anything a shot reaches, seen or not.
                distance = MathF.Min(distance, Vector2.Distance(guide, mouse));
            }
            float bodyAngle = MathF.Atan2(world.Y - pivot.Y, world.X - pivot.X);
            float delta = Angle.ToSpan(cursorAngle, bodyAngle, aim.Guided && contact.Solution.IsHit ? contact.Solution.Angle : bodyAngle);
            if (aim.Weapon.Kind == WeaponKind.Handheld && contact.Character is not null)
            {
                // A body close by fills a wide angle: measured to its point nearest the cursor (zero with the cursor on it).
                Vector2 a = cam.WorldToScreen(contact.BoundsMin), b = cam.WorldToScreen(contact.BoundsMax);
                Vector2 onBody = Vector2.Clamp(mouse, Vector2.Min(a, b), Vector2.Max(a, b));
                distance = MathF.Min(distance, Vector2.Distance(onBody, mouse));
                Vector2 onBodyWorld = cam.ScreenToWorld(onBody);
                float bodyDelta = Angle.Delta(cursorAngle, MathF.Atan2(onBodyWorld.Y - pivot.Y, onBodyWorld.X - pivot.X));
                delta = MathF.Abs(bodyDelta) < MathF.Abs(delta) ? bodyDelta : delta;
            }
            aim.Candidates[aim.CandidateCount++] = new LockCandidate(contact.Id, distance / scale, delta, contact.Shootable);
            scores[count++] = (contact.Id, distance / scale);
        }
        // A held weapon's focus: the nearest by pixels, kept until another is clearly nearer.
        aim.HandheldFocus = aim.Weapon.Kind == WeaponKind.Handheld ? Focus.Cursor(scores.AsSpan(0, count), aim.HandheldFocus, Focus.MarginPixels) : -1;
    }

    /// <summary>
    /// Where <paramref name="contact"/>'s lead marker shows on screen (GuideMarker), or null when its line never crosses it;
    /// the HUD draws it from this same call, at its <paramref name="drawScale"/>.
    /// </summary>
    public Vector2? Marker(Camera cam, Contact contact, float drawScale) =>
        Place(cam, contact.AimMarkDisplay, contact.CursorOrigin ?? aim.Weapon.PivotDisplay, drawScale, out _);

    /// <summary>
    /// The guide marker for a lead mark at <paramref name="mark"/> whose cursor direction is measured from
    /// <paramref name="origin"/> (world display units): on the lead inside the screen's safe area, else on the line to it
    /// (<paramref name="projected"/>); null when that line never crosses the screen. The one rule the lock and the HUD share.
    /// </summary>
    public static Vector2? Place(Camera cam, Vector2 mark, Vector2 origin, float drawScale, out bool projected)
    {
        float inset = GuideInset * drawScale;
        Vector2 lead = cam.WorldToScreen(mark), from = cam.WorldToScreen(origin);
        NumVector2? marker = GuideMarker.Place(new NumVector2(lead.X, lead.Y), new NumVector2(from.X, from.Y),
            new NumVector2(inset, inset), new NumVector2(GameMain.GraphicsWidth - inset, GameMain.GraphicsHeight - inset), out projected);
        return marker is { } m ? new Vector2(m.X, m.Y) : null;
    }

    /// <summary>
    /// The guide's target: the followed one; else what the cursor is on (what a press takes); else the suggested one; else
    /// the nearest (no shot reaches any: the picture still has a focus).
    /// </summary>
    public Contact? ChooseGuide(Character me, double now)
    {
        if (aim.Assist.TargetId >= 0 && aim.Contacts.TryGet(aim.Assist.TargetId, out Contact locked))
        {
            return locked;
        }
        if (CursorTarget() is { } onCursor)
        {
            return onCursor;
        }
        if (Suggest(me, now) is { } suggested)
        {
            return suggested;
        }
        Contact? nearest = null;
        foreach (Contact contact in aim.Contacts.Contacts)
        {
            nearest = nearest is null || contact.Distance < nearest.Distance ? contact : nearest;
        }
        return nearest;
    }

    /// <summary>
    /// The target a press would take, the cursor on it within the capture zone: a held weapon's focus; at a turret the best
    /// capture score, with no pixel margin (scores are 0 to 1), kept while no other is clearly better.
    /// </summary>
    private Contact? CursorTarget()
    {
        if (aim.Weapon.Kind == WeaponKind.Handheld)
        {
            return NearCursor(aim.HandheldFocus) && aim.Contacts.TryGet(aim.HandheldFocus, out Contact aimed) ? aimed : null;
        }
        int count = 0;
        for (int i = 0; i < aim.CandidateCount; i++)
        {
            scores[count++] = (aim.Candidates[i].Id, aim.Assist.Score(aim.Candidates[i]));
        }
        int current = aim.Guide is { } guide && aim.Assist.TargetId < 0 ? guide.Id : -1;
        int id = Focus.Cursor(scores.AsSpan(0, count), current, margin: 0f);
        return id >= 0 && float.IsFinite(ScoreOf(id)) && aim.Contacts.TryGet(id, out Contact chosen) ? chosen : null;
    }

    private float ScoreOf(int id)
    {
        for (int i = 0; i < aim.CandidateCount; i++)
        {
            if (aim.Candidates[i].Id == id)
            {
                return aim.Assist.Score(aim.Candidates[i]);
            }
        }
        return float.PositiveInfinity;
    }

    private bool NearCursor(int id)
    {
        for (int i = 0; i < aim.CandidateCount; i++)
        {
            if (aim.Candidates[i].Id == id)
            {
                return aim.Candidates[i].CursorDistance <= aim.Assist.CaptureRadius;
            }
        }
        return false;
    }

    /// <summary>The cheapest target to deal with (Focus.Suggest); the suggestion holds until another is clearly cheaper.</summary>
    private Contact? Suggest(Character me, double now)
    {
        List<Contact> contacts = aim.Contacts.Contacts;
        if (prospects.Length < contacts.Count)
        {
            prospects = new Prospect[Math.Max(contacts.Count, prospects.Length * 2)];
        }
        bool turret = aim.Weapon.Kind == WeaponKind.Turret;
        Submarine? own = turret ? aim.Weapon.Item.Submarine : me.Submarine;
        for (int i = 0; i < contacts.Count; i++)
        {
            Contact contact = contacts[i];
            Vector2 at = new(contact.Position.X * 100f, contact.Position.Y * 100f);
            Vector2 threatened = me.WorldPosition;
            if (turret && aim.Weapon.Item.Submarine is { } hull)
            {
                Rectangle borders = hull.Borders;
                Vector2 min = hull.WorldPosition + new Vector2(borders.X, borders.Y - borders.Height);
                threatened = Vector2.Clamp(at, min, min + new Vector2(borders.Width, borders.Height));
            }
            float distance = Vector2.Distance(at, threatened) / 100f;
            NumVector2 relative = contact.Velocity - aim.Weapon.Launcher.CarrierVelocity;
            float closing = distance > 0.01f ? (relative.X * (threatened.X - at.X) + relative.Y * (threatened.Y - at.Y)) / (distance * 100f) : 0f;
            if (contact.Character is { } being)
            {
                closing = Focus.Closing(closing, contact.Velocity.Length(), aim.Context.Relations.PursuitOf(being)); // the server's word on what it is after
            }
            float vitality = contact.Character is { MaxVitality: > 0f } character ? character.Vitality / character.MaxVitality : 1f;
            prospects[i] = new Prospect(contact.Id, contact.Solution.IsHit, contact.Blocked,
                contact.Solution.IsHit ? Angle.Delta(aim.Weapon.BarrelAngle, contact.Solution.Angle) : 0f, contact.Solution.FlightTime,
                distance, closing, vitality, own is not null && contact.Character?.Submarine == own);
        }
        int released = now - aim.ReleasedAt < Focus.ReleasedSeconds ? aim.Released : -1;
        float turnRate = turret ? aim.Weapon.Dynamics.MaxSpeed : Focus.HandTurnRate;
        int id = Focus.Suggest(prospects.AsSpan(0, contacts.Count), turnRate, aim.Suggested, released);
        aim.Suggested = id;
        return aim.Contacts.TryGet(id, out Contact chosen) ? chosen : null;
    }

    /// <summary>The followed target (or a held weapon's focus) losing vitality is a hit: the HUD flashes its brackets, also on the killing shot.</summary>
    public void NoteHits(double now)
    {
        int focus = aim.Assist.TargetId >= 0 ? aim.Assist.TargetId : aim.Weapon.Kind == WeaponKind.Handheld ? aim.HandheldFocus : -1;
        if (!aim.Contacts.TryGet(focus, out Contact contact) || contact.Character is not { } character)
        {
            return;
        }
        float vitality = character.Vitality;
        if (vitality < contact.LastVitality - 0.01f)
        {
            contact.HitAt = now;
        }
        contact.LastVitality = vitality;
    }
}
