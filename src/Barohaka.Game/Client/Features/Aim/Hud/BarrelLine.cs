using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Core.Aim;
using Barohaka.Core.Mathematics;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.Features.Aim.Hud;

/// <summary>
/// The round's flight if fired now. At a turret (or a flying round's weapon in open water) the fire path, dashed up to
/// what it meets: green on an enemy, red on anyone else alive or the own hull, ink otherwise; fainter past the round's
/// deactivation; the round's blast where it ends; a pulsing warning where it would strike the own hull. A held weapon
/// with smart vision: the infrared laser up to what the shot meets (gold while the lock follows). Otherwise, if asked
/// for, a faint dashed line along the barrel.
/// </summary>
internal sealed class BarrelLine(AimWords words)
{
    private const float PlainLineMetres = 120f;

    private bool warning;
    private Vector2 warningAt;

    // This frame's drawn pose of a held weapon (HeldAim.Carry): where the game draws its body, and its rotation.
    private bool carry;
    private NumVector2 from, to;
    private float fromAngle, toAngle;

    /// <summary>The own-hull warning stays where the shot would strike: a reserve.</summary>
    public void Plan(AimFrame aim, HudFrame hud, bool showTrajectory)
    {
        FirePath path = aim.Path;
        warning = showTrajectory && aim.ShotKnown && path.Valid && path.End == PathEnd.OwnSubmarine;
        if (!warning)
        {
            return;
        }
        float s = hud.Scale;
        TakePose(aim);
        warningAt = hud.Camera.WorldToScreen(Shown(aim, path.Points[path.Count - 1]));
        Vector2 size = hud.Texts.Measure(words.OwnHull);
        // The text over the strike point, the warning sign to its left, reaching 0.6 of its size under its centre.
        Vector2 min = warningAt - new Vector2(size.X / 2f + 16f * s, 12f * s + size.Y);
        float bottom = warningAt.Y - 12f * s + size.Y / 2f + 0.6f * 6f * s;
        hud.Layout.Reserve(new NumVector2(min.X, min.Y), new NumVector2(warningAt.X + size.X / 2f, bottom));
    }

    public void Draw(SpriteBatch sb, AimFrame aim, HudFrame hud, bool showTrajectory, bool handLine)
    {
        if (!showTrajectory || !aim.ShotKnown)
        {
            return;
        }
        float s = hud.Scale, width = MathF.Max(1f, Theme.Stroke * s);
        TakePose(aim);
        if (aim.Path.Valid)
        {
            Path(sb, aim, hud, width);
            return;
        }
        if (aim.Hand.Valid)
        {
            Laser(sb, aim.Hand, Barrel(aim), hud, aim.Phase == Core.Targeting.AssistPhase.Following, width);
            return;
        }
        if (!handLine)
        {
            return; // without smart vision a plain handheld weapon shows no line unless asked for
        }
        float length = aim.TryGet(aim.LockedId, out ContactMark locked) && locked.Solution.IsHit
            ? MathF.Min(PlainLineMetres, locked.Distance * 1.1f) : PlainLineMetres;
        Vector2 start = hud.Camera.WorldToScreen(Barrel(aim));
        Vector2 end = hud.Camera.WorldToScreen(Drawn(aim.Muzzle + new Vector2(MathF.Cos(aim.BarrelAngle), MathF.Sin(aim.BarrelAngle)) * length * 100f));
        hud.Pen.Dashed(sb, start, end, Theme.Ink * 0.22f, MathF.Max(1f, width * 0.75f), 10f * s, 8f * s);
    }

    /// <summary>This frame's drawn pose of a held weapon, when one is held (<see cref="HeldAim.Carry"/>).</summary>
    private void TakePose(AimFrame aim)
    {
        carry = aim.HeldBody is not null;
        if (carry)
        {
            Vector2 drawn = aim.HeldBody!.DrawPosition;
            (from, fromAngle) = (new NumVector2(aim.HeldAt.X, aim.HeldAt.Y), aim.HeldAngle);
            (to, toAngle) = (new NumVector2(drawn.X, drawn.Y), aim.HeldBody.DrawRotation);
        }
    }

    /// <summary>A point carried from the held weapon's newest physics pose to where the game draws it this frame.</summary>
    private Vector2 Drawn(Vector2 point)
    {
        if (!carry)
        {
            return point;
        }
        NumVector2 p = HeldAim.Carry(new NumVector2(point.X, point.Y), from, fromAngle, to, toAngle);
        return new Vector2(p.X, p.Y);
    }

    /// <summary>
    /// Where a line along the barrel starts, as drawn this frame: a held weapon's real muzzle (where the game spawns its
    /// round), not the aim's muzzle, which sits on the line from the arm's aim source and a few centimetres off the barrel.
    /// </summary>
    private Vector2 Barrel(AimFrame aim) => Drawn(carry ? aim.Pivot : aim.Muzzle);

    /// <summary>A point of the fire path where it is drawn this frame: turned with the barrel, carried with a held weapon.</summary>
    private Vector2 Shown(AimFrame aim, Vector2 point) => Drawn(Follow(aim, point));

    /// <summary>
    /// The path is rebuilt 20 times a second; each frame it is turned by the barrel's motion since and moved with the
    /// pivot, so it follows the barrel at the frame rate instead of stepping.
    /// </summary>
    private static Vector2 Follow(AimFrame aim, Vector2 point)
    {
        float turn = Angle.Delta(aim.Path.Angle, aim.BarrelAngle);
        float cos = MathF.Cos(turn), sin = MathF.Sin(turn);
        Vector2 r = point - aim.Path.Pivot;
        return aim.Pivot + new Vector2(r.X * cos - r.Y * sin, r.X * sin + r.Y * cos);
    }

    private void Path(SpriteBatch sb, AimFrame aim, HudFrame hud, float width)
    {
        FirePath path = aim.Path;
        Pen pen = hud.Pen;
        float s = hud.Scale, lineWidth = MathF.Max(1f, width * 0.9f), phase = 0f;
        Color color = ColorOf(path.End);
        bool handheld = aim.Kind == WeaponKind.Handheld;
        // A held weapon's dots leave from its real muzzle too, as its laser does.
        Vector2 shift = handheld ? Barrel(aim) - Shown(aim, path.Points[0]) : Vector2.Zero;
        float total = Length(path.Points, path.Count), along = 0f;
        Vector2 previous = hud.Camera.WorldToScreen(Shown(aim, path.Points[0]) + shift), stops = previous;
        for (int i = 1; i < path.Count; i++)
        {
            along += Vector2.Distance(path.Points[i - 1], path.Points[i]);
            Vector2 next = hud.Camera.WorldToScreen(Shown(aim, path.Points[i]) + Converging(shift, along, total));
            stops = i == path.ReachIndex ? next : stops;
            float harmless = i > path.ReachIndex ? 0.4f : 1f; // past deactivation the round flies on, harmless
            if (handheld)
            {
                pen.Dashed(sb, previous, next, color * (0.7f * harmless), lineWidth * 1.6f, 1.5f * s, 7f * s, phase); // dots
            }
            else
            {
                pen.Dashed(sb, previous, next, color * (0.55f * harmless), lineWidth, 7f * s, 6f * s, phase);
            }
            phase += Vector2.Distance(previous, next);
            previous = next;
        }
        if (path.BlastRadius > 0f && path.End != PathEnd.Horizon)
        {
            Vector2 edge = hud.Camera.WorldToScreen(Shown(aim, path.Points[path.Count - 1]) + new Vector2(path.BlastRadius, 0f));
            pen.Ring(sb, previous, MathF.Max(Vector2.Distance(edge, previous), 4f * s), (path.Danger ? Theme.Hostile : color) * 0.45f, width, 32);
        }
        if (path.End != PathEnd.Horizon)
        {
            Cross(sb, pen, previous, 5f * s, color * 0.9f, width * 1.3f);
        }
        if (warning)
        {
            // The barrel points into the own hull: said where the shot would strike, pulsing.
            float pulse = 0.65f + 0.35f * MathF.Sin((float)hud.Now * 8f);
            Vector2 size = hud.Texts.Measure(words.OwnHull);
            pen.Warning(sb, previous - new Vector2(size.X / 2f + 10f * s, 12f * s - size.Y / 2f), 6f * s, Theme.Hostile * pulse, width);
            pen.Text(sb, GUIStyle.SmallFont, words.OwnHull, previous - new Vector2(0f, 12f * s), Theme.Hostile * pulse, new Vector2(0.5f, 1f), size);
        }
        if (path.ReachIndex < path.Count - 1)
        {
            pen.Ring(sb, stops, 4f * s, color * 0.7f, width, 12); // where it stops harming, on the dots as drawn
        }
    }

    /// <summary>
    /// The smart vision's infrared aiming laser: a bright beam with a soft glow from the muzzle to where the shot lands
    /// and its spot there; full on an enemy (spot ringed), red on the own side or a neutral (hold fire), dimmer short of
    /// them (spot crossed), fading out with nothing met. A falling round's curve is a line of dots. It leaves from the
    /// barrel's real muzzle (<paramref name="muzzle"/>, as drawn) and meets the shot's line where it lands, as a zeroed laser.
    /// </summary>
    private void Laser(SpriteBatch sb, HandLine shot, Vector2 muzzle, HudFrame hud, bool locked, float width)
    {
        Pen pen = hud.Pen;
        float s = hud.Scale;
        bool enemy = shot.End is PathEnd.HostileCharacter or PathEnd.HostileSubmarine;
        bool friend = shot.End is PathEnd.Character or PathEnd.OwnSubmarine;
        Color color = friend ? Theme.Hostile : locked ? Theme.LaserLocked : Theme.Laser;
        float strength = enemy || friend ? 1f : shot.End == PathEnd.Horizon ? 0.4f : 0.7f;
        float core = MathF.Max(1f, width * 0.8f), phase = 0f;
        Vector2 shift = muzzle - Drawn(shot.Points[0]);
        float total = Length(shot.Points, shot.Count), along = 0f;
        Vector2 previous = hud.Camera.WorldToScreen(muzzle);
        for (int i = 1; i < shot.Count; i++)
        {
            along += Vector2.Distance(shot.Points[i - 1], shot.Points[i]);
            Vector2 next = hud.Camera.WorldToScreen(Drawn(shot.Points[i]) + Converging(shift, along, total));
            if (shot.Curved)
            {
                pen.Dashed(sb, previous, next, color * (0.9f * strength), core * 1.8f, 1.5f * s, 6f * s, phase); // dots
            }
            else
            {
                float fade = shot.End == PathEnd.Horizon ? 1f - (float)i / shot.Count : 1f; // out of range it thins to nothing
                pen.Line(sb, previous, next, color * (0.16f * strength * fade), core * 4.5f, shadow: false);
                pen.Line(sb, previous, next, color * (0.95f * strength * fade), core, shadow: false);
            }
            phase += Vector2.Distance(previous, next);
            previous = next;
        }
        if (shot.End == PathEnd.Horizon)
        {
            return;
        }
        pen.Dot(sb, previous, 5f * s, color * (0.25f * strength), shadow: false);
        pen.Dot(sb, previous, 2f * s, color * strength, shadow: false);
        if (enemy || friend)
        {
            pen.Ring(sb, previous, 7f * s, color * 0.9f, width * 1.2f, 16);
        }
        else
        {
            Cross(sb, pen, previous, 4f * s, color * 0.6f, width, shadow: false);
        }
        if (shot.BlastRadius > 0f)
        {
            Vector2 edge = hud.Camera.WorldToScreen(Drawn(shot.Points[shot.Count - 1]) + new Vector2(shot.BlastRadius, 0f));
            pen.Ring(sb, previous, MathF.Max(Vector2.Distance(edge, previous), 4f * s), (shot.Danger ? Theme.Hostile : color) * 0.45f, width, 32);
        }
    }

    /// <summary>
    /// The move that puts a line's start on the real muzzle, shrinking along it to none where it ends: the line leaves
    /// the barrel and meets the shot where it lands.
    /// </summary>
    private static Vector2 Converging(Vector2 shift, float along, float total) => total > 0f ? shift * MathF.Max(0f, 1f - along / total) : Vector2.Zero;

    private static float Length(Vector2[] points, int count)
    {
        float length = 0f;
        for (int i = 1; i < count; i++)
        {
            length += Vector2.Distance(points[i - 1], points[i]);
        }
        return length;
    }

    private static void Cross(SpriteBatch sb, Pen pen, Vector2 at, float arm, Color color, float width, bool shadow = true)
    {
        pen.Line(sb, at - new Vector2(arm), at + new Vector2(arm), color, width, shadow);
        pen.Line(sb, at + new Vector2(-arm, arm), at + new Vector2(arm, -arm), color, width, shadow);
    }

    /// <summary>What a shot ends on, as a colour: green on an enemy, red on anyone else alive or the own hull, ink otherwise.</summary>
    private static Color ColorOf(PathEnd end) => end switch
    {
        PathEnd.HostileSubmarine or PathEnd.HostileCharacter => Theme.Friendly,
        PathEnd.Character or PathEnd.OwnSubmarine => Theme.Hostile,
        _ => Theme.Ink,
    };
}
