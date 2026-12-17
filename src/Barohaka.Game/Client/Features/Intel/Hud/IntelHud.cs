using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Client.World.Intel;
using Barohaka.Core.Combat;
using Barohaka.Core.Geometry;
using Barohaka.Core.Layout;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Intel.Hud;

/// <summary>
/// The intelligence on the HUD, most important first (a label laid out first keeps its place): armed detonators (a ring
/// at the blast's reach beating faster as the time runs out, the time on a dark plate over the detonator, what it holds
/// and the reach under it; off screen an arrow at the edge with the time), the rebels' tags over their heads, then the
/// mission targets (<see cref="WantedMarks"/>).
/// </summary>
internal sealed class IntelHud(ClientContext context)
{
    private const int BombTime = 30, BombContents = 31, BombEdge = 32, Rebel = 33;

    private readonly WantedMarks wanted = new();

    /// <summary>Each kind of target in its own colour: gold to bring or collect, red to destroy or kill, green to rescue, cyan to scan or fix.</summary>
    public static Color KindColor(TargetKind kind) => kind switch
    {
        TargetKind.Destroy or TargetKind.Kill => Theme.Hostile,
        TargetKind.Rescue => Theme.Friendly,
        TargetKind.Scan or TargetKind.Fix => Theme.Self,
        _ => Theme.Lock,
    };

    public void Plan(HudFrame hud, Character me, IntelWords words, List<Bomb> bombs, List<Wanted> targets)
    {
        float s = hud.Scale;
        foreach (Bomb bomb in bombs)
        {
            if (bomb.Item.Removed)
            {
                continue;
            }
            Vector2 point = hud.Camera.WorldToScreen(Where(bomb));
            Vector2 time = TimeOf(hud, words, bomb).Size;
            if (!OnScreen(hud, point))
            {
                if (Edge(hud, point, out Vector2 tip, out Vector2 direction))
                {
                    Ask(hud, BombEdge, bomb.Item.ID, tip - direction * 36f * s, time, -time.Y / 2f, false, 95);
                }
                continue;
            }
            Ask(hud, BombTime, bomb.Item.ID, point - new Vector2(0f, 10f * s), time + new Vector2(10f * s, 3f * s), 0f, false, 95);
            Vector2 contents = hud.Texts.Measure(bomb.Contents), reach = bomb.Reach > 0f ? hud.Texts.Number(words.Metres, Metres(bomb.Reach)).Size : Vector2.Zero;
            Ask(hud, BombContents, bomb.Item.ID, point + new Vector2(0f, 11f * s), new Vector2(MathF.Max(contents.X, reach.X), contents.Y + reach.Y), 0f, true, 90);
        }
        foreach (var (character, _) in context.Intel.Suspects)
        {
            if (Head(hud, character, out Vector2 over))
            {
                Vector2 word = hud.Texts.Times(words.Rebel, 88).Size;
                hud.Layout.Request(HudLayout.LabelId(Rebel, character.ID), HudLayout.LabelId(Rebel, 0), Callouts.Num(over),
                    Callouts.Num(new Vector2(word.X + 32f * s, word.Y)), 0f, below: false, priority: 75);
            }
        }
        wanted.Plan(hud, me, words, targets);
    }

    public void Draw(SpriteBatch sb, HudFrame hud, Character me, IntelWords words, List<Bomb> bombs, List<Wanted> targets)
    {
        float s = hud.Scale, width = MathF.Max(1f, Theme.Stroke * 1.2f * s);
        wanted.Draw(sb, hud, me, words, targets);
        foreach (var (character, _) in context.Intel.Suspects)
        {
            if (!Head(hud, character, out Vector2 over) || !hud.Layout.TryGet(HudLayout.LabelId(Rebel, character.ID), out LaidLabel label) || !label.Head)
            {
                continue;
            }
            var (text, size) = label.Count > 1 ? hud.Texts.Times(words.Rebel, label.Count) : (words.Rebel, hud.Texts.Measure(words.Rebel));
            Callouts.Leader(hud.Pen, sb, over, label, Theme.Suspect * 0.6f, width, 8f * s);
            Vector2 at = Callouts.Centred(label, size.X + 32f * s, 0f);
            hud.Pen.Warning(sb, at + new Vector2(10f * s, size.Y / 2f), 6f * s, Theme.Suspect, width);
            hud.Pen.Text(sb, GUIStyle.SmallFont, text, at + new Vector2(22f * s, 0f), Theme.Suspect, Vector2.Zero, size);
        }
        foreach (Bomb bomb in bombs)
        {
            if (!bomb.Item.Removed)
            {
                DrawBomb(sb, hud, words, bomb, width);
            }
        }
    }

    private void DrawBomb(SpriteBatch sb, HudFrame hud, IntelWords words, in Bomb bomb, float width)
    {
        float s = hud.Scale;
        Vector2 world = Where(bomb), point = hud.Camera.WorldToScreen(world);
        float beat = 0.6f + 0.4f * MathF.Sin((float)hud.Now * MathHelper.TwoPi * IntelRules.BeatsPerSecond(bomb.Seconds));
        var (time, timeSize) = TimeOf(hud, words, bomb);
        if (!OnScreen(hud, point))
        {
            if (Edge(hud, point, out Vector2 tip, out Vector2 direction))
            {
                hud.Pen.Chevron(sb, tip, direction, 12f * s, Theme.Bomb, width * 1.4f);
                hud.Pen.Warning(sb, tip - direction * 24f * s, 7f * s, Theme.Bomb, width);
                if (Laid(hud, BombEdge, bomb.Item.ID, out LaidLabel edge))
                {
                    hud.Pen.Text(sb, GUIStyle.SmallFont, time, Callouts.Centred(edge, timeSize.X, 0f), Theme.Bomb, Vector2.Zero, timeSize);
                }
            }
            return;
        }
        if (bomb.Reach > 0f)
        {
            float radius = MathF.Max(bomb.Reach * hud.Camera.Zoom, 6f * s);
            hud.Pen.Ring(sb, point, radius, Theme.Bomb * (0.35f + 0.35f * beat), width, 48);
            hud.Pen.Ring(sb, point, radius * (0.25f + 0.75f * ((float)hud.Now % 1f)), Theme.Bomb * 0.25f, width, 48);
        }
        hud.Pen.Warning(sb, point, 9f * s, Theme.Bomb * beat, width * 1.2f);
        if (Laid(hud, BombTime, bomb.Item.ID, out LaidLabel plate))
        {
            // The time on a dark plate, so it reads over any background.
            hud.Pen.Fill(sb, Callouts.Xna(plate.Min), Callouts.Xna(plate.Max), Theme.Shadow * 0.6f);
            hud.Pen.Text(sb, GUIStyle.SmallFont, time, Callouts.Centred(plate, timeSize.X, 1.5f * s), Theme.Bomb, Vector2.Zero, timeSize);
        }
        if (Laid(hud, BombContents, bomb.Item.ID, out LaidLabel under))
        {
            Vector2 contents = hud.Texts.Measure(bomb.Contents);
            hud.Pen.Text(sb, GUIStyle.SmallFont, bomb.Contents, Callouts.Centred(under, contents.X, 0f), Theme.Bomb * 0.85f, Vector2.Zero, contents);
            if (bomb.Reach > 0f)
            {
                var (reach, size) = hud.Texts.Number(words.Metres, Metres(bomb.Reach));
                hud.Pen.Text(sb, GUIStyle.SmallFont, reach, Callouts.Centred(under, size.X, contents.Y), Theme.Ink * 0.7f, Vector2.Zero, size);
            }
        }
    }

    private static (string Text, Vector2 Size) TimeOf(HudFrame hud, IntelWords words, in Bomb bomb) =>
        bomb.Seconds is { } t ? hud.Texts.Tenths(words.Seconds, (int)MathF.Ceiling(t * 10f)) : (words.Armed, hud.Texts.Measure(words.Armed));

    /// <summary>A detonator carried is where its carrier is.</summary>
    private static Vector2 Where(in Bomb bomb) => (bomb.Item.GetRootInventoryOwner() ?? bomb.Item).WorldPosition;

    /// <summary>Over a character's head (its highest limb), on screen or near it.</summary>
    private static bool Head(HudFrame hud, Character character, out Vector2 over)
    {
        over = default;
        if (character.Removed || character.IsDead)
        {
            return false; // checked first: a removed character's limbs make the game log an error
        }
        float top = character.DrawPosition.Y;
        foreach (Limb limb in character.AnimController.Limbs)
        {
            if (!limb.IsSevered && !limb.Hidden)
            {
                top = MathF.Max(top, limb.DrawPosition.Y);
            }
        }
        over = hud.Camera.WorldToScreen(new Vector2(character.DrawPosition.X, top)) - new Vector2(0f, 12f * hud.Scale);
        return OnScreen(hud, over, 40f * hud.Scale);
    }

    private static void Ask(HudFrame hud, int kind, int entity, Vector2 anchor, Vector2 size, float gap, bool below, int priority) =>
        hud.Layout.Request(HudLayout.LabelId(kind, entity), HudLayout.LabelId(kind, entity), Callouts.Num(anchor), Callouts.Num(size), gap, below, priority);

    private static bool Laid(HudFrame hud, int kind, int entity, out LaidLabel label) =>
        hud.Layout.TryGet(HudLayout.LabelId(kind, entity), out label) && label.Head;

    public static bool OnScreen(HudFrame hud, Vector2 point, float margin = 0f) =>
        point.X >= -margin && point.Y >= -margin && point.X <= hud.Screen.Width + margin && point.Y <= hud.Screen.Height + margin;

    public static bool Edge(HudFrame hud, Vector2 point, out Vector2 tip, out Vector2 direction)
    {
        bool found = ScreenEdge.Toward(Callouts.Num(point), new System.Numerics.Vector2(hud.Screen.Width, hud.Screen.Height), 40f * hud.Scale,
            out System.Numerics.Vector2 at, out System.Numerics.Vector2 toward);
        (tip, direction) = (Callouts.Xna(at), Callouts.Xna(toward));
        return found;
    }

    public static int Metres(float distance) => (int)MathF.Round(distance / 100f);
}
