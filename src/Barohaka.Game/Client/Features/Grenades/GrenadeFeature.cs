using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Client.World;
using Barohaka.Core.Combat;
using Barohaka.Core.Geometry;
using Barohaka.Core.Layout;
using Barohaka.Core.Runtime;
using Barohaka.Core.Settings;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Grenades;

/// <summary>
/// Grenade warnings, part of smart vision's visor (an option, Hud.Grenades). Every armed grenade near the player (thrown,
/// lying or rolling, or held with its pin pulled, by anyone) gets a warning sign with the seconds left, pulsing faster as
/// they run out, and a ring at its blast's reach; red when the player stands inside it. Out of view but close, a chevron
/// at the screen's edge points to it with the same countdown. Inside any blast's reach, an alert at the top says so with
/// the time left. Grenades close together, all with the player inside their reach or all not, show the soonest once.
/// </summary>
internal sealed class GrenadeFeature(ClientContext context) : Feature, ITicked, IHudDrawer
{
    private const int TimerKind = 20, EdgeKind = 21;

    private readonly Explosives explosives = new();
    private readonly ThrowPrediction prediction = new();
    private readonly List<(int Id, float Distance)> timers = [];
    private string seconds = "{0} s", alertFormat = "{0}", alertText = "";
    private int alertTenths = -1;
    private float soonest = float.PositiveInfinity;

    public override string Name => "grenades";

    public override bool IsWanted(ModSettings settings) => settings.Hud.Grenades;

    protected internal override void OnRoundChanged()
    {
        explosives.Clear();
        prediction.Reset();
    }

    protected internal override void OnDisable() => prediction.Reset();

    public void Tick(ClientContext context, float deltaTime)
    {
        if (!context.SmartVisionOn)
        {
            prediction.Reset();
            return;
        }
        double now = Timing.TotalTime;
        explosives.Scan(Character.Controlled, now);
        prediction.Update(Character.Controlled, explosives, now);
    }

    public void Plan(HudFrame hud)
    {
        timers.Clear();
        soonest = float.PositiveInfinity;
        if (!context.SmartVisionOn || Character.Controlled is not { } me)
        {
            return;
        }
        seconds = context.Texts.Get("unit.seconds");
        alertFormat = context.Texts.Get("grenade.alert");
        float s = hud.Scale;
        foreach (Armed grenade in explosives.Armed)
        {
            if (!Where(hud, me, grenade, out float left, out bool inside, out Vector2 point, out bool onScreen))
            {
                continue;
            }
            if (inside)
            {
                soonest = MathF.Min(soonest, left);
            }
            Vector2 size = hud.Texts.Tenths(seconds, (int)MathF.Ceiling(left * 10f)).Size;
            int key = HudLayout.LabelId(TimerKind, inside ? 1 : 0);
            if (onScreen)
            {
                // The time over the sign's top, the sign over the grenade.
                int id = HudLayout.LabelId(TimerKind, grenade.Item.ID);
                timers.Add((id, left));
                hud.Layout.Request(id, key, Callouts.Num(point - new Vector2(0f, 33f * s)), Callouts.Num(size), 0f, below: false, priority: 80);
            }
            else if (Edge(hud, point, out Vector2 tip, out Vector2 direction))
            {
                int id = HudLayout.LabelId(EdgeKind, grenade.Item.ID);
                timers.Add((id, left));
                hud.Layout.Request(id, HudLayout.LabelId(EdgeKind, inside ? 1 : 0), Callouts.Num(tip - direction * 28f * s + new Vector2(0f, 10f * s)), Callouts.Num(size),
                    0f, below: true, priority: 80);
            }
        }
        if (float.IsFinite(soonest))
        {
            var (min, max) = AlertBox(hud);
            hud.Layout.Reserve(Callouts.Num(min), Callouts.Num(max));
        }
        prediction.Plan(hud, seconds);
    }

    public void Draw(SpriteBatch sb, HudFrame hud)
    {
        if (!context.SmartVisionOn || Character.Controlled is not { } me)
        {
            return;
        }
        prediction.Draw(sb, hud, seconds);
        float s = hud.Scale, width = MathF.Max(1f, Theme.Stroke * 1.2f * s);
        foreach (Armed grenade in explosives.Armed)
        {
            if (!Where(hud, me, grenade, out float left, out bool inside, out Vector2 point, out bool onScreen))
            {
                continue;
            }
            Color color = inside ? Theme.Hostile : Theme.Grenade;
            float pulse = 0.7f + 0.3f * MathF.Sin((float)hud.Now * FuseRules.PulseRate(left));
            int id;
            if (onScreen)
            {
                float radius = Vector2.Distance(hud.Camera.WorldToScreen(grenade.Item.DrawPosition + new Vector2(grenade.Reach, 0f)), point);
                hud.Pen.Ring(sb, point, MathF.Max(radius, 8f * s), color * (0.32f * pulse), width, 48);
                hud.Pen.Warning(sb, point - new Vector2(0f, 24f * s), 9f * s, color * pulse, width);
                id = HudLayout.LabelId(TimerKind, grenade.Item.ID);
            }
            else if (Edge(hud, point, out Vector2 tip, out Vector2 direction))
            {
                hud.Pen.Chevron(sb, tip, direction, 13f * s, color * pulse, width * 1.2f);
                hud.Pen.Warning(sb, tip - direction * 28f * s, 8f * s, color * pulse, width);
                id = HudLayout.LabelId(EdgeKind, grenade.Item.ID);
            }
            else
            {
                continue;
            }
            if (hud.Layout.TryGet(id, out LaidLabel label) && label.Head)
            {
                var (near, _) = Callouts.Span(hud.Layout, timers, label);
                var (text, size) = hud.Texts.Tenths(seconds, (int)MathF.Ceiling(near * 10f));
                hud.Pen.Text(sb, GUIStyle.SmallFont, text, Callouts.Centred(label, size.X, 0f), color, Vector2.Zero, size);
            }
        }
        if (float.IsFinite(soonest))
        {
            Alert(sb, hud);
        }
    }

    /// <summary>An armed grenade still burning: its time left, whether the player is inside its reach, where it is on screen.</summary>
    private static bool Where(HudFrame hud, Character me, in Armed grenade, out float left, out bool inside, out Vector2 point, out bool onScreen)
    {
        (left, inside, point, onScreen) = (0f, false, default, false);
        if (grenade.Item.Removed || Explosives.Remaining(grenade.Item, grenade.Fuse) is not { } remaining)
        {
            return false;
        }
        left = remaining;
        float distance = Vector2.Distance(me.WorldPosition, grenade.Item.DrawPosition);
        inside = distance <= grenade.Reach;
        point = hud.Camera.WorldToScreen(grenade.Item.DrawPosition);
        onScreen = hud.Screen.Contains(point.ToPoint());
        // Out of view, only while it is close enough to matter.
        return onScreen || distance <= grenade.Reach * 1.5f + 500f;
    }

    private static bool Edge(HudFrame hud, Vector2 point, out Vector2 tip, out Vector2 direction)
    {
        bool found = ScreenEdge.Toward(Callouts.Num(point), new System.Numerics.Vector2(hud.Screen.Width, hud.Screen.Height), 40f * hud.Scale,
            out System.Numerics.Vector2 at, out System.Numerics.Vector2 toward);
        (tip, direction) = (Callouts.Xna(at), Callouts.Xna(toward));
        return found;
    }

    /// <summary>Inside a blast's reach: an alert at the top with the soonest burst's time, under the vision's hazard alert.</summary>
    private void Alert(SpriteBatch sb, HudFrame hud)
    {
        float s = hud.Scale;
        float pulse = 0.75f + 0.25f * MathF.Sin((float)hud.Now * 12f);
        var (min, max) = AlertBox(hud);
        Vector2 size = hud.Texts.Measure(alertText);
        var at = new Vector2(hud.Screen.Width / 2f, 150f * s);
        hud.Pen.Fill(sb, min + new Vector2(14f * s, 0f), max, Theme.Shadow * 0.6f);
        hud.Pen.Warning(sb, at + new Vector2(-size.X / 2f - 24f * s, size.Y / 2f), 7f * s, Theme.Hostile * pulse, MathF.Max(1f, Theme.Stroke * 1.2f * s));
        hud.Pen.Text(sb, GUIStyle.SmallFont, alertText, at, Theme.Hostile * pulse, new Vector2(0.5f, 0f), size);
    }

    /// <summary>The alert's box, its sign included; its text made only when the tenths change.</summary>
    private (Vector2 Min, Vector2 Max) AlertBox(HudFrame hud)
    {
        int tenths = (int)MathF.Ceiling(soonest * 10f);
        if (tenths != alertTenths)
        {
            alertTenths = tenths;
            alertText = string.Format(System.Globalization.CultureInfo.CurrentCulture, alertFormat, hud.Texts.Tenths(seconds, tenths).Text);
        }
        float s = hud.Scale;
        Vector2 size = hud.Texts.Measure(alertText);
        var at = new Vector2(hud.Screen.Width / 2f, 150f * s);
        return (at - new Vector2(size.X / 2f + 26f * s, 4f * s), at + new Vector2(size.X / 2f + 12f * s, size.Y + 4f * s));
    }
}
