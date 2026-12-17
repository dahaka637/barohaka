using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using System.Diagnostics.CodeAnalysis;
using Barohaka.Core.Geometry;
using Barohaka.Core.Layout;
using Barohaka.Core.Relations;
using Barohaka.Core.Targeting;
using Barohaka.Core.Runtime;
using Barohaka.Core.Settings;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Threats;

/// <summary>
/// Threat arrows (T1, an option): while the map is open and the player is at no weapon (the aim has its own marks),
/// hostiles within 120 m but out of view get a chevron at the screen's edge, brighter the closer, those that would cover
/// one another joined into one with how many; those in view a small
/// mark over the body (a hollow triangle for creatures, a diamond for people) unless smart vision is on (its brackets mark
/// them already); intruders in the player's own submarine at full strength, with a double chevron. Scanned four times a
/// second; the drawing reuses the scan.
/// </summary>
internal sealed class ThreatFeature(ClientContext context) : Feature, ITicked, IHudDrawer
{
    /// <summary>Hostiles farther than this are not shown, display units (120 m).</summary>
    private const float Range = 12000f;

    private const double ScanSeconds = 0.25;

    /// <summary>Label kind of the arrows' counts (<see cref="HudLayout.LabelId"/>).</summary>
    private const int CountKind = 40;

    private readonly List<(Character Character, bool Intruder, bool Hunting)> threats = [];
    private readonly List<(int Id, Vector2 Tip, Vector2 Direction, Color Color, float Size, bool Intruder)> edges = [];
    private readonly EdgeArrows arrows = new();
    private double nextScan;

    public override string Name => "threats";

    public override bool IsWanted(ModSettings settings) => settings.Hud.ThreatArrows;

    protected internal override void OnRoundChanged() => Forget();

    protected internal override void OnDisable() => Forget();

    private void Forget()
    {
        threats.Clear();
        edges.Clear();
        arrows.Clear();
        arrows.Forget();
    }

    public void Tick(ClientContext context, float deltaTime)
    {
        double now = Timing.TotalTime;
        if (now < nextScan)
        {
            return;
        }
        nextScan = now + ScanSeconds;
        threats.Clear();
        if (Character.Controlled is not { } me || me.ViewTarget is Item)
        {
            return;
        }
        foreach (Character character in context.Frame.Characters)
        {
            if (character.Removed || character.IsDead || !character.Enabled || character == me || Vector2.DistanceSquared(character.WorldPosition, me.WorldPosition) > Range * Range
                || context.Relations.Of(character).Relation != Relation.Hostile)
            {
                continue;
            }
            threats.Add((character, me.Submarine is not null && character.Submarine == me.Submarine, context.Relations.PursuitOf(character) == Pursuit.Us));
        }
    }

    public void Plan(HudFrame hud)
    {
        edges.Clear();
        arrows.Clear();
        if (threats.Count == 0 || !Shown(out Character? me))
        {
            return;
        }
        float s = hud.Scale;
        var screen = new System.Numerics.Vector2(hud.Screen.Width, hud.Screen.Height);
        foreach (var (character, intruder, hunting) in threats)
        {
            if (character.Removed || character.IsDead)
            {
                continue; // checked first: a removed character's position makes the game log an error
            }
            Vector2 point = hud.Camera.WorldToScreen(character.DrawPosition);
            if (hud.Screen.Contains(point.ToPoint()) || !ScreenEdge.Toward(Callouts.Num(point), screen, 34f * s, out var at, out var toward))
            {
                continue;
            }
            float closeness = 1f - Math.Clamp(Vector2.Distance(character.WorldPosition, me.WorldPosition) / Range, 0f, 1f);
            bool strong = intruder || hunting;
            // Inside the submarine, or coming at the player or it (the server's word): full strength; the rest fade with distance.
            Color color = Theme.Hostile * (strong ? 1f : 0.35f + 0.6f * closeness);
            float size = (strong ? 13f : 10f) * s;
            // A joined arrow is drawn as its intruder, else one coming at us, else the nearest.
            arrows.Add(character.ID, at, size, intruder ? 3f : hunting ? 2f : closeness);
            edges.Add((character.ID, Callouts.Xna(at), Callouts.Xna(toward), color, size, intruder));
        }
        arrows.Join();
        for (int i = 0; i < edges.Count; i++)
        {
            if (arrows.LeadOf(i) == i && arrows.Members(i) > 1)
            {
                var edge = edges[i];
                Vector2 size = hud.Texts.Number("×{0}", arrows.Members(i)).Size;
                int id = HudLayout.LabelId(CountKind, edge.Id);
                hud.Layout.Request(id, id, Callouts.Num(edge.Tip - edge.Direction * (edge.Size + 10f * s)), Callouts.Num(size), -size.Y / 2f, below: false, priority: 30);
            }
        }
    }

    public void Draw(SpriteBatch sb, HudFrame hud)
    {
        if (threats.Count == 0 || !Shown(out _))
        {
            return;
        }
        float s = hud.Scale, width = MathF.Max(1f, Theme.Stroke * 1.2f * s);
        if (!context.SmartVisionOn)
        {
            foreach (var (character, intruder, hunting) in threats)
            {
                if (!character.Removed && !character.IsDead && hud.Screen.Contains(hud.Camera.WorldToScreen(character.DrawPosition).ToPoint()))
                {
                    Mark(sb, hud, character, intruder || hunting, width * 0.85f);
                }
            }
        }
        for (int i = 0; i < edges.Count; i++)
        {
            if (arrows.LeadOf(i) != i)
            {
                continue;
            }
            var (id, tip, direction, color, size, intruder) = edges[i];
            hud.Pen.Chevron(sb, tip, direction, size, color, width);
            if (intruder)
            {
                hud.Pen.Chevron(sb, tip - direction * 7f * s, direction, 13f * s, color, width);
            }
            if (arrows.Members(i) > 1 && hud.Layout.TryGet(HudLayout.LabelId(CountKind, id), out LaidLabel label) && label.Head)
            {
                var (text, textSize) = hud.Texts.Number("×{0}", arrows.Members(i));
                hud.Pen.Text(sb, GUIStyle.SmallFont, text, new Vector2(label.Min.X, label.Min.Y), color, Vector2.Zero, textSize);
            }
        }
    }

    /// <summary>The arrows belong to the map: closed (M), they go with it; at a weapon the aim has its own.</summary>
    private bool Shown([NotNullWhen(true)] out Character? me)
    {
        me = Character.Controlled;
        return me is not null && me.ViewTarget is not Item && context.Settings.Map.Visible;
    }

    /// <summary>A small mark over the highest limb: legible at any zoom, no text.</summary>
    private static void Mark(SpriteBatch sb, HudFrame hud, Character character, bool strong, float width)
    {
        float s = hud.Scale, top = character.DrawPosition.Y;
        foreach (Limb limb in character.AnimController.Limbs)
        {
            if (!limb.IsSevered)
            {
                top = MathF.Max(top, limb.DrawPosition.Y);
            }
        }
        Vector2 point = hud.Camera.WorldToScreen(new Vector2(character.DrawPosition.X, top)) - new Vector2(0f, 14f * s);
        Color color = Theme.Hostile * (strong ? 1f : 0.85f);
        if (character.IsHuman)
        {
            hud.Pen.Diamond(sb, point, 5f * s, color, width);
        }
        else
        {
            float size = 6f * s;
            Vector2 left = point + new Vector2(-size, -size * 0.6f), right = point + new Vector2(size, -size * 0.6f), bottom = point + new Vector2(0f, size);
            hud.Pen.Line(sb, left, right, color, width);
            hud.Pen.Line(sb, right, bottom, color, width);
            hud.Pen.Line(sb, bottom, left, color, width);
        }
        hud.Pen.Dot(sb, point, 1.8f * s, color);
    }
}
