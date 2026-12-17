using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Core.World;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Vision.Hud;

/// <summary>
/// The closed part of every door and hatch in view (an option, off by default), under the beings' outlines: a faint
/// steel fill and a thin edge, so a closed one is told from an open one at a glance. The part is the panel as the game
/// draws it (Door.Draw): a door's hangs from its top (its bottom when flipped), a hatch's from its left (its right when
/// flipped), shrinking as it opens. A broken door blocks nothing; duct blocks and sealed junctions are no doors (<see cref="DoorRules"/>).
/// </summary>
internal static class ClosedDoors
{
    public static void Draw(SpriteBatch sb, HudFrame hud)
    {
        float width = MathF.Max(1f, Theme.Stroke * hud.Scale);
        foreach (Door door in Door.DoorList)
        {
            Item item = door.Item;
            float closed = 1f - door.OpenState;
            if (closed <= 0f || door.IsBroken || door.Body is not { } body || item.Removed || item.HiddenInGame
                || !DoorRules.Passable(item.Prefab.ShowInStatusMonitor, item.IsHidden, item.NonInteractable, door.Stuck)
                || !Beings.InView(hud.Camera, item.DrawPosition, 200f))
            {
                continue;
            }
            // World units, Y up: the panel's size is its body's, centred on the item as the game places it.
            Vector2 size = FarseerPhysics.ConvertUnits.ToDisplayUnits(new Vector2(body.Width, body.Height));
            Vector2 min = item.DrawPosition - size / 2f, max = item.DrawPosition + size / 2f;
            if (door.IsHorizontal)
            {
                (min.X, max.X) = item.FlippedX ? (max.X - size.X * closed, max.X) : (min.X, min.X + size.X * closed);
            }
            else
            {
                (min.Y, max.Y) = item.FlippedY ? (min.Y, min.Y + size.Y * closed) : (max.Y - size.Y * closed, max.Y);
            }
            Vector2 a = hud.Camera.WorldToScreen(min), b = hud.Camera.WorldToScreen(max);
            Vector2 low = Vector2.Min(a, b), high = Vector2.Max(a, b);
            hud.Pen.Fill(sb, low, high, Theme.Steel * 0.12f);
            Color edge = Theme.Steel * 0.6f;
            hud.Pen.Line(sb, low, new Vector2(high.X, low.Y), edge, width, shadow: false);
            hud.Pen.Line(sb, new Vector2(high.X, low.Y), high, edge, width, shadow: false);
            hud.Pen.Line(sb, high, new Vector2(low.X, high.Y), edge, width, shadow: false);
            hud.Pen.Line(sb, new Vector2(low.X, high.Y), low, edge, width, shadow: false);
        }
    }
}
