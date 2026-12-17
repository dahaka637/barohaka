using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Client.World.Hazards;
using Barohaka.Core.Layout;
using Barohaka.Core.World;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Vision.Hud;

/// <summary>
/// Harmful zones on screen, tagged like a visor: a slowly turning ring of six arcs at the zone's reach and a tag with
/// the kind and the distance, from the ring's upper right. Zones of a kind close together share one tag, with the
/// distances from the nearest to the farthest (the layout joins them); a tag pushed aside keeps a leader to its ring.
/// </summary>
internal sealed class HazardTags(VisionWords words)
{
    private const int Kind = 10;
    private const int Arcs = 6;

    private readonly List<(int Id, float Distance)> asked = [];

    public void Plan(HudFrame hud, IReadOnlyList<HazardZone> zones)
    {
        asked.Clear();
        float s = hud.Scale;
        Vector2 me = Character.Controlled?.WorldPosition ?? Vector2.Zero;
        for (int i = 0; i < zones.Count; i++)
        {
            HazardZone zone = zones[i];
            if (!Shown(hud, zone, out Vector2 center, out float radius))
            {
                continue;
            }
            float distance = Vector2.Distance(me, zone.Position);
            int id = HudLayout.LabelId(Kind, i);
            asked.Add((id, distance));
            // Sized for the widest span the joined tag can show, so it never spills past the box the layout gave it.
            Vector2 name = hud.Texts.Measure(words.Tag(zone.Kind)), metres = Vector2.Max(hud.Texts.Number(words.Metres, Metres(distance)).Size, Callouts.WidestSpan(hud.Texts, words.Metres));
            var size = new Vector2(MathF.Max(name.X, metres.X), name.Y + metres.Y);
            hud.Layout.Request(id, HudLayout.LabelId(Kind, 1 + (int)zone.Kind), Callouts.Num(Anchor(center, radius)), Callouts.Num(size), 10f * s, below: false, priority: 20);
        }
    }

    public void Draw(SpriteBatch sb, HudFrame hud, IReadOnlyList<HazardZone> zones)
    {
        float s = hud.Scale, width = MathF.Max(1f, Theme.Stroke * s);
        float turn = (float)(hud.Now * 0.25 % MathHelper.TwoPi);
        for (int i = 0; i < zones.Count; i++)
        {
            HazardZone zone = zones[i];
            if (!Shown(hud, zone, out Vector2 center, out float radius))
            {
                continue;
            }
            Color color = ColorOf(zone.Kind) * (zone.Active ? 0.8f : 0.55f);
            for (int a = 0; a < Arcs; a++)
            {
                hud.Pen.Arc(sb, center, radius, turn + a * MathHelper.TwoPi / Arcs, MathHelper.TwoPi / Arcs * 0.62f, color * 0.65f, width, 10);
            }
            hud.Pen.Dot(sb, center, 3f * s, color, shadow: false);
            if (!hud.Layout.TryGet(HudLayout.LabelId(Kind, i), out LaidLabel label) || !label.Head)
            {
                continue;
            }
            Vector2 anchor = Anchor(center, radius);
            Callouts.Leader(hud.Pen, sb, anchor, label, color * 0.85f, width, 14f * s);
            string name = words.Tag(zone.Kind);
            Vector2 nameSize = hud.Texts.Measure(name);
            hud.Pen.Text(sb, GUIStyle.SmallFont, name, Callouts.Centred(label, nameSize.X, 0f), color, Vector2.Zero, nameSize);
            var (near, far) = Callouts.Span(hud.Layout, asked, label);
            var (distance, size) = hud.Texts.Range(words.Metres, Metres(near), Metres(far));
            hud.Pen.Text(sb, GUIStyle.SmallFont, distance, Callouts.Centred(label, size.X, nameSize.Y), Theme.Ink * 0.7f, Vector2.Zero, size);
        }
    }

    /// <summary>A harmful zone (not a current) within view, its centre and ring on screen.</summary>
    private static bool Shown(HudFrame hud, in HazardZone zone, out Vector2 center, out float radius)
    {
        center = hud.Camera.WorldToScreen(zone.Position);
        radius = MathF.Max(Vector2.Distance(hud.Camera.WorldToScreen(zone.Position + new Vector2(zone.Radius, 0f)), center), 6f * hud.Scale);
        return zone.Damaging && zone.Kind != HazardKind.Current && Beings.InView(hud.Camera, zone.Position, zone.Radius);
    }

    private static Vector2 Anchor(Vector2 center, float radius) => center + new Vector2(MathF.Cos(-MathHelper.PiOver4), MathF.Sin(-MathHelper.PiOver4)) * radius;

    private static int Metres(float distance) => (int)MathF.Round(distance / 100f);

    public static Color ColorOf(HazardKind kind) => kind switch
    {
        HazardKind.Vent => Theme.Vent,
        HazardKind.Spores => Theme.Spores,
        HazardKind.Web => Theme.Web,
        HazardKind.Gas => Theme.Gas,
        _ => Theme.Toxin,
    };
}
