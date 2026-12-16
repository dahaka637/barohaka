using Barohaka.Aim;
using Barohaka.Core.Geometry;
using Barohaka.Core.Settings;
using Barohaka.Localization;
using Barohaka.Tactical;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Rendering;

/// <summary>Smart vision's visor on the HUD: the outlines composed, hazards, eggs and minerals, hostile marks, the panel and the alert.</summary>
internal sealed partial class VisionModule
{
    // The visor's labels on the world, laid out with the other kinds' (docs/04-visual-language.md §5); what each label of
    // the frame stands for, in the order they were added.
    private readonly Callouts hazardTags = new(context.Labels, below: false), pointNames = new(context.Labels, below: true),
        hostileDistances = new(context.Labels, below: true);
    private readonly List<(HazardKind Kind, Color Color)> hazardsTagged = [];
    private readonly List<(string Name, Color Color)> pointsNamed = [];
    private readonly Dictionary<string, int> nameKeys = new(StringComparer.Ordinal);

    /// <summary>A distance in display units as whole metres.</summary>
    private static int Metres(float distance) => (int)MathF.Round(distance / 100f);

    public void DrawHud(SpriteBatch spriteBatch, Camera cam)
    {
        if (context.Settings.Current.Camera.Sight != SightMode.NightVision || !applied)
        {
            return;
        }
        RefreshTexts();
        EnsureVignette();
        int width = GameMain.GraphicsWidth, height = GameMain.GraphicsHeight;
        var screen = new Rectangle(0, 0, width, height);
        float s = Draw.Scale;
        float line = MathF.Max(1f, Theme.Stroke * s);

        // The beings' outlines, over the whole picture (the tube itself toned the world's frame, see Tube): the game's HUD
        // batch is set aside for a blend of our own, then begun again exactly as the game begins it (GameScreen.Draw),
        // before the rest of the HUD.
        if (outlinesReady && edges is not null)
        {
            spriteBatch.End();
            try
            {
                // A thin edge with a soft glow (the edge again a pixel around it), no fill. Added light: every channel is
                // scaled (the game's Color * float scales the alpha alone, which an added blend ignores).
                var glow = new Color(Glow, Glow, Glow, Glow);
                Rectangle area = outlineArea;
                spriteBatch.Begin(SpriteSortMode.Deferred, AddBlend, SamplerState.PointClamp, null, null);
                foreach (Point direction in Spread)
                {
                    spriteBatch.Draw(edges, new Rectangle(area.X + direction.X, area.Y + direction.Y, area.Width, area.Height), area, glow);
                }
                spriteBatch.Draw(edges, area, area, Color.White);
                spriteBatch.End();
            }
            finally
            {
                spriteBatch.Begin(SpriteSortMode.Deferred, null, GUI.SamplerState, null, GameMain.ScissorTestEnable);
            }
        }

        DrawHazards(spriteBatch, cam, s, line);
        DrawPoints(spriteBatch, cam, s, line);
        DrawHostileMarks(spriteBatch, cam, s, line);

        // The eyepiece's soft edge, then the visor's own readouts above it.
        spriteBatch.Draw(vignette!, screen, Color.White);
        DrawPanel(spriteBatch, s);
        DrawInsideAlert(spriteBatch, s);
    }

    private static Color HazardColor(HazardKind kind) => kind switch
    {
        HazardKind.Vent => Theme.Vent,
        HazardKind.Spores => Theme.Spores,
        HazardKind.Web => Theme.Web,
        HazardKind.Gas => Theme.Gas,
        _ => Toxin,
    };

    private static string HazardKey(HazardKind kind) => kind switch
    {
        HazardKind.Vent => "hazard.vent",
        HazardKind.Spores => "hazard.spores",
        HazardKind.Web => "hazard.web",
        HazardKind.Gas => "hazard.gas",
        _ => "hazard.damage",
    };

    /// <summary>
    /// Harmful zones on screen, tagged like a visor: a slowly turning ring of six arcs at the zone's reach, a short leader
    /// line from its upper right to a small tag with the kind and the distance. Zones of a kind close together share one
    /// tag, on the highest of them, with the distances from the nearest to the farthest.
    /// </summary>
    private void DrawHazards(SpriteBatch sb, Camera cam, float s, float width)
    {
        Character? me = Character.Controlled;
        float turn = (float)(Timing.TotalTime * 0.25 % MathHelper.TwoPi);
        hazardTags.Begin(s);
        hazardsTagged.Clear();
        foreach (HazardZone zone in context.Scene.Hazards)
        {
            if (!zone.Damaging || zone.Kind == HazardKind.Current || !InView(cam, zone.Position, zone.Radius))
            {
                continue;
            }
            Color color = HazardColor(zone.Kind) * (zone.Active ? 0.8f : 0.55f);
            Vector2 center = cam.WorldToScreen(zone.Position);
            float radius = MathF.Max(Vector2.Distance(cam.WorldToScreen(zone.Position + new Vector2(zone.Radius, 0f)), center), 6f * s);
            const int Arcs = 6;
            for (int i = 0; i < Arcs; i++)
            {
                float start = turn + i * MathHelper.TwoPi / Arcs;
                Draw.Arc(sb, center, radius, start, MathHelper.TwoPi / Arcs * 0.62f, color * 0.65f, width, 10);
            }
            Draw.Dot(sb, center, 3f * s, color, shadow: false);
            Vector2 anchor = center + new Vector2(MathF.Cos(-MathHelper.PiOver4), MathF.Sin(-MathHelper.PiOver4)) * radius;
            float distance = me is null ? 0f : Vector2.Distance(me.WorldPosition, zone.Position);
            var (min, max) = HazardTag(anchor, hazardTexts[zone.Kind].Tag, me is null ? Vector2.Zero : context.TextCache.Number(metres, Metres(distance)).Size, s);
            hazardTags.Add(HashCode.Combine(zone.Position.X, zone.Position.Y), (int)zone.Kind, anchor, min, max, distance);
            hazardsTagged.Add((zone.Kind, color));
        }
        hazardTags.Join();
        for (int n = 0; n < hazardTags.Groups; n++)
        {
            LabelSet.Group group = hazardTags[n];
            var (kind, color) = hazardsTagged[group.Highest];
            Vector2 anchor = hazardTags.Point(group.Highest);
            string name = hazardTexts[kind].Tag;
            var (distance, distanceSize) = me is null ? ("", Vector2.Zero) : context.TextCache.Range(metres, Metres(group.Near), Metres(group.Far));
            var (min, max) = HazardTag(anchor, name, distanceSize, s);
            float shift = hazardTags.Place(min, max);
            Vector2 elbow = anchor + new Vector2(10f * s, -10f * s + shift);
            Vector2 end = elbow + new Vector2(14f * s, 0f);
            Draw.Line(sb, anchor, elbow, color * 0.85f, width);
            Draw.Line(sb, elbow, end, color * 0.85f, width);
            Vector2 text = end + new Vector2(3f * s, 0f);
            Draw.Text(sb, GUIStyle.SmallFont, name, text, color, new Vector2(0f, 1f), context.TextCache.Measure(name));
            if (distance.Length > 0)
            {
                Draw.Text(sb, GUIStyle.SmallFont, distance, text, Theme.Ink * 0.7f, Vector2.Zero, distanceSize);
            }
        }
    }

    /// <summary>A hazard's tag at the end of its leader from <paramref name="anchor"/>: the kind over the line, the distance under it.</summary>
    private (Vector2 Min, Vector2 Max) HazardTag(Vector2 anchor, string name, Vector2 distanceSize, float s)
    {
        Vector2 text = anchor + new Vector2(27f * s, -10f * s);
        Vector2 nameSize = context.TextCache.Measure(name);
        return (text - new Vector2(0f, nameSize.Y), text + new Vector2(MathF.Max(nameSize.X, distanceSize.X), distanceSize.Y));
    }

    /// <summary>Eggs, minerals and toxin vents: a mark in their colour, the name under the cursor (several of the same close together, once with how many).</summary>
    private void DrawPoints(SpriteBatch sb, Camera cam, float s, float width)
    {
        Vector2 mouse = PlayerInput.MousePosition;
        pointNames.Begin(s);
        pointsNamed.Clear();
        nameKeys.Clear();
        foreach (Point2 point in points)
        {
            if (point.Item.Removed || point.Item.ParentInventory is not null)
            {
                continue;
            }
            Vector2 at = cam.WorldToScreen(point.Item.WorldPosition);
            Color color = point.Kind switch { PointKind.Egg => Egg, PointKind.Mineral => Mineral, _ => Toxin };
            switch (point.Kind)
            {
                case PointKind.Egg:
                    Draw.Ring(sb, at, 7f * s, color * 0.85f, width * 1.2f, 16);
                    Draw.Ring(sb, at, 3f * s, color * 0.6f, width, 10);
                    break;
                case PointKind.Mineral:
                    Draw.Diamond(sb, at, 6f * s, color * 0.9f, width * 1.2f);
                    Draw.Dot(sb, at, 2f * s, color, shadow: false);
                    break;
                default:
                    Draw.Warning(sb, at, 8f * s, color, width * 1.2f);
                    break;
            }
            if (Vector2.Distance(mouse, at) < 24f * s)
            {
                string name = point.Item.Name;
                if (!nameKeys.TryGetValue(name, out int key))
                {
                    nameKeys[name] = key = nameKeys.Count;
                }
                pointNames.Add(point.Item.ID, key, at + new Vector2(0f, 8f * s), context.TextCache.Measure(name), 0f);
                pointsNamed.Add((name, color));
            }
        }
        pointNames.Join();
        for (int n = 0; n < pointNames.Groups; n++)
        {
            LabelSet.Group group = pointNames[n];
            var (name, color) = pointsNamed[group.First];
            var (text, size) = group.Count > 1 ? context.TextCache.Times(name, group.Count) : (name, context.TextCache.Measure(name));
            Vector2 at = group.Count > 1 ? new Vector2(group.Middle, group.Bottom) : pointNames.Point(group.First);
            Vector2 label = pointNames.Place(sb, at, size, color * 0.6f, width);
            Draw.Text(sb, GUIStyle.SmallFont, text, label, color, new Vector2(0.5f, 0f), size);
        }
    }

    /// <summary>
    /// Hostiles in view: brackets that breathe in and out around the body, and the distance under it; hostiles close
    /// together share one, from the nearest to the farthest, under them all.
    /// </summary>
    private void DrawHostileMarks(SpriteBatch sb, Camera cam, float s, float width)
    {
        Character? me = Character.Controlled;
        if (me is null)
        {
            return;
        }
        float wave = MathF.Sin((float)Timing.TotalTime * 3f);
        hostileDistances.Begin(s);
        foreach (Character being in beings)
        {
            if (being.Removed || being.IsDead || context.Hostility.Of(me, being) != Relation.Hostile)
            {
                continue;
            }
            Vector2 min = new(float.MaxValue), max = new(float.MinValue);
            foreach (Limb limb in being.AnimController.Limbs)
            {
                if (limb.Removed || limb.Hidden || limb.IsSevered)
                {
                    continue;
                }
                Vector2 at = cam.WorldToScreen(limb.WorldPosition);
                float radius = MathF.Max((limb.body?.GetMaxExtent() ?? 0.2f) * 50f * cam.Zoom, 3f);
                min = Vector2.Min(min, at - new Vector2(radius));
                max = Vector2.Max(max, at + new Vector2(radius));
            }
            if (min.X >= max.X)
            {
                continue;
            }
            Vector2 pad = new((7f + 2f * wave) * s);
            Draw.Brackets(sb, min - pad, max + pad, MathF.Min(10f * s, (max.X - min.X) / 3f + 4f * s), Hostile, width * 1.2f);
            float distance = Vector2.Distance(me.WorldPosition, being.WorldPosition);
            hostileDistances.Add(being.ID, 0, new Vector2((min.X + max.X) / 2f, max.Y + pad.Y - 1f * s), context.TextCache.Number(metres, Metres(distance)).Size,
                distance, max.Y - min.Y + 2f * pad.Y);
        }
        hostileDistances.Join();
        for (int n = 0; n < hostileDistances.Groups; n++)
        {
            LabelSet.Group group = hostileDistances[n];
            var (text, size) = context.TextCache.Range(metres, Metres(group.Near), Metres(group.Far));
            Vector2 at = group.Count > 1 ? new Vector2(group.Middle, group.Bottom) : hostileDistances.Point(group.First);
            Vector2 label = hostileDistances.Place(sb, at, size, Hostile * 0.6f, width);
            Draw.Text(sb, GUIStyle.SmallFont, text, label, Hostile, new Vector2(0.5f, 0f), size);
        }
    }

    /// <summary>
    /// The visor's panel, under the game's crew and command buttons: its name, the hostiles in view, and the player's
    /// exposure to lamp light as a bar of five with its word (shadow, half light, exposed).
    /// </summary>
    private void DrawPanel(SpriteBatch sb, float s)
    {
        var at = new Vector2(16f * s, 72f * s);
        Vector2 titleSize = context.TextCache.Measure(title);
        Draw.Text(sb, GUIStyle.SmallFont, title, at, Readout * 0.85f, Vector2.Zero, titleSize);
        at.Y += titleSize.Y;
        var (hostiles, hostilesSize) = context.TextCache.Number(hostilesFormat, hostilesInView);
        Draw.Text(sb, GUIStyle.SmallFont, hostiles, at, hostilesInView > 0 ? Hostile : Theme.Ink * 0.65f, Vector2.Zero, hostilesSize);
        at.Y += hostilesSize.Y + 3f * s;
        Vector2 lightSize = context.TextCache.Measure(lightWord);
        Draw.Text(sb, GUIStyle.SmallFont, lightWord, at, Theme.Ink * 0.65f, Vector2.Zero, lightSize);
        float level = Math.Clamp(shownExposure, 0f, 1f);
        Color tone = level < ShadowBelow ? Shade : level < LitAbove ? Dim : Lit;
        string word = level < ShadowBelow ? shadowWord : level < LitAbove ? dimWord : litWord;
        float x = at.X + lightSize.X + 6f * s, mid = at.Y + lightSize.Y / 2f;
        for (int i = 0; i < 5; i++)
        {
            bool on = level > i / 5f + 0.02f;
            var min = new Vector2(x + i * 7f * s, mid - 3f * s);
            Draw.Fill(sb, min, min + new Vector2(5f * s, 6f * s), on ? tone : Theme.Ink * 0.15f);
        }
        Draw.Text(sb, GUIStyle.SmallFont, word, new Vector2(x + 38f * s, at.Y), tone, Vector2.Zero, context.TextCache.Measure(word));
    }

    /// <summary>Standing inside a harmful zone: a pulsing alert at the top with its kind.</summary>
    private void DrawInsideAlert(SpriteBatch sb, float s)
    {
        if (inside is not { } kind)
        {
            return;
        }
        string text = hazardTexts[kind].Alert;
        float pulse = 0.7f + 0.3f * MathF.Sin((float)Timing.TotalTime * 6f);
        Vector2 size = context.TextCache.Measure(text);
        var at = new Vector2(GameMain.GraphicsWidth / 2f, 110f * s);
        Draw.Fill(sb, at - new Vector2(size.X / 2f + 10f * s, 3f * s), at + new Vector2(size.X / 2f + 10f * s, size.Y + 3f * s), Theme.Shadow * 0.55f);
        Draw.Warning(sb, at + new Vector2(-size.X / 2f - 20f * s, size.Y / 2f), 6f * s, HazardColor(kind) * pulse, MathF.Max(1f, Theme.Stroke * s));
        Draw.Text(sb, GUIStyle.SmallFont, text, at, HazardColor(kind) * pulse, new Vector2(0.5f, 0f), size);
    }

    private void RefreshTexts()
    {
        if (textVersion == Texts.Localizer.Version)
        {
            return;
        }
        textVersion = Texts.Localizer.Version;
        title = Texts.Get("vision.title");
        hostilesFormat = Texts.Get("vision.hostiles");
        metres = Texts.Get("unit.meters");
        lightWord = Texts.Get("vision.light");
        shadowWord = Texts.Get("vision.light.shadow");
        dimWord = Texts.Get("vision.light.dim");
        litWord = Texts.Get("vision.light.lit");
        string insideFormat = Texts.Get("vision.inside");
        hazardTexts.Clear();
        foreach (HazardKind kind in Enum.GetValues<HazardKind>())
        {
            string tag = Texts.Get(HazardKey(kind)).ToUpperInvariant();
            hazardTexts[kind] = (tag, string.Format(System.Globalization.CultureInfo.InvariantCulture, insideFormat, tag));
        }
    }
}
