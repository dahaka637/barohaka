using Barohaka.Aim;
using Barohaka.Core.Settings;
using Barohaka.Rendering;
using Barohaka.Runtime;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Threats;

/// <summary>
/// Threat arrows: while the map is open and the player is not at a weapon (the aim overlay has its own), hostile characters
/// near the player but outside the view get a chevron at the screen edge, brighter the closer they are; those in view get a
/// small mark above the body (a hollow triangle with a dot for creatures, a diamond with a dot for humans), so a threat is
/// noticed in a dark or busy scene; intruders inside the player's own submarine are drawn at full strength.
/// Scanned a few times per second; drawing reuses the snapshot.
/// </summary>
internal sealed class ThreatModule(ClientContext context) : Module, IUpdates, IDrawsHudOverlay
{
    /// <summary>Hostiles farther than this are not shown, display units (120 m).</summary>
    private const float Range = 12000f;

    private const double ScanSeconds = 0.25;

    private readonly List<(Character Character, bool Intruder)> threats = [];
    private double nextScan;

    public override string Name => "threats";

    public override bool IsWanted(BarohakaSettings settings) => settings.General.Vision && settings.Hud.ThreatArrows;

    protected internal override void OnRoundChanged() => threats.Clear();

    public void Update(float deltaTime)
    {
        double now = Timing.TotalTime;
        if (now < nextScan)
        {
            return;
        }
        nextScan = now + ScanSeconds;
        threats.Clear();
        Character? me = Character.Controlled;
        if (me is null || me.ViewTarget is Item)
        {
            return;
        }
        foreach (Character character in Character.CharacterList)
        {
            if (character.IsDead || !character.Enabled || character == me || Vector2.DistanceSquared(character.WorldPosition, me.WorldPosition) > Range * Range
                || context.Hostility.Of(me, character) != Relation.Hostile)
            {
                continue;
            }
            threats.Add((character, me.Submarine is not null && character.Submarine == me.Submarine));
        }
    }

    public void DrawHudOverlay(SpriteBatch spriteBatch, Camera cam)
    {
        Character? me = Character.Controlled;
        // The arrows belong to the map: closed (M), they go with it.
        if (threats.Count == 0 || me is null || me.ViewTarget is Item || context.FreeCameraActive || !context.Settings.Current.Map.Visible)
        {
            return;
        }
        float s = Draw.Scale;
        float width = MathF.Max(1f, Theme.Stroke * 1.2f * s);
        var screen = new Rectangle(0, 0, GameMain.GraphicsWidth, GameMain.GraphicsHeight);
        Vector2 center = new(screen.Width / 2f, screen.Height / 2f);
        float margin = 34f * s;
        foreach (var (character, intruder) in threats)
        {
            if (character.Removed || character.IsDead)
            {
                continue;
            }
            Vector2 point = cam.WorldToScreen(character.DrawPosition);
            if (screen.Contains(point.ToPoint()))
            {
                DrawMark(spriteBatch, cam, character, intruder, width * 0.85f, s);
                continue;
            }
            if (!ScreenEdge.Toward(point, margin, out Vector2 tip, out Vector2 direction))
            {
                continue;
            }
            float closeness = 1f - Math.Clamp(Vector2.Distance(character.WorldPosition, me.WorldPosition) / Range, 0f, 1f);
            Color color = Theme.Hostile * (intruder ? 1f : 0.35f + 0.6f * closeness);
            Draw.Chevron(spriteBatch, tip, direction, (intruder ? 13f : 10f) * s, color, width);
            if (intruder)
            {
                Draw.Chevron(spriteBatch, tip - direction * 7f * s, direction, 13f * s, color, width);
            }
        }
    }

    /// <summary>A small mark over the highest limb: legible at any zoom, no text.</summary>
    private static void DrawMark(SpriteBatch sb, Camera cam, Character character, bool intruder, float width, float s)
    {
        float top = character.DrawPosition.Y;
        foreach (Limb limb in character.AnimController.Limbs)
        {
            if (!limb.IsSevered)
            {
                top = MathF.Max(top, limb.DrawPosition.Y);
            }
        }
        Vector2 point = cam.WorldToScreen(new Vector2(character.DrawPosition.X, top)) - new Vector2(0f, 14f * s);
        Color color = Theme.Hostile * (intruder ? 1f : 0.85f);
        if (character.IsHuman)
        {
            Draw.Diamond(sb, point, 5f * s, color, width);
        }
        else
        {
            float size = 6f * s;
            Vector2 left = point + new Vector2(-size, -size * 0.6f), right = point + new Vector2(size, -size * 0.6f), bottom = point + new Vector2(0f, size);
            Draw.Line(sb, left, right, color, width);
            Draw.Line(sb, right, bottom, color, width);
            Draw.Line(sb, bottom, left, color, width);
        }
        Draw.Dot(sb, point, 1.8f * s, color);
    }
}
