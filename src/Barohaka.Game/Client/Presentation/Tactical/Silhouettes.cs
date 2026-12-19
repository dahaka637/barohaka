using Barohaka.Client.World;
using Barohaka.Client.World.Hazards;
using Barohaka.Client.World.Tactical;
using Barohaka.Core.Combat;
using Barohaka.Core.Relations;
using Barohaka.Core.World;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using PhysicsShape = Barotrauma.PhysicsBody.Shape;

namespace Barohaka.Client.Presentation.Tactical;

/// <summary>
/// A being on a map or the sonar in its real shape and pose: every limb's collider (circle, capsule or box, as the game
/// builds it) where it is in this frame, first a pixel wider in the relation's colour, then over it in a dark tint of
/// it. Both passes are opaque, so overlapping limbs merge into one body with a thin edge around the whole of it, the
/// way the smart vision outlines beings. Cost: a few quads per limb, only for beings big enough on screen to show a shape.
/// </summary>
internal sealed class Silhouettes(Pen pen)
{
    /// <summary>
    /// A being smaller than this on screen (its reach, pixels at UI scale 1) is a mark, not a shape: about the smallest a
    /// body still reads as one (a little under the ring it would get, so shapes reach a wider display than rings did).
    /// </summary>
    public const float LeastReachPixels = 2f;

    /// <summary>At most this many shapes a frame; the rest stay marks.</summary>
    public const int MostPerFrame = 40;

    /// <summary>
    /// How much of the relation's colour the dark inside keeps: most on a small body (so a few pixels still read as a
    /// coloured shape, as the ring they replace did), least on a big one (a dark body with a thin edge).
    /// </summary>
    private const float SmallInsideTint = 0.75f, LargeInsideTint = 0.3f;

    /// <summary>Reach on screen, pixels at UI scale 1, from which a body gets the large tint.</summary>
    private const float LargeReachPixels = 15f;

    /// <summary>Draws <paramref name="who"/>'s body; false when it has none to draw (the caller then draws its mark).</summary>
    /// <param name="reach">The being's reach on screen, pixels.</param>
    public bool TryDraw(SpriteBatch sb, in Viewport view, Character who, Color edge, float reach, float s)
    {
        if (who.Removed || who.AnimController?.Limbs is not { Length: > 0 } limbs)
        {
            return false;
        }
        float grow = MathF.Max(1f, 1.1f * s);
        float size = Math.Clamp((reach / s - LeastReachPixels) / (LargeReachPixels - LeastReachPixels), 0f, 1f);
        Color inside = Color.Lerp(Theme.Shadow, edge, MathHelper.Lerp(SmallInsideTint, LargeInsideTint, size));
        inside.A = 255;
        edge.A = 255;
        Pass(sb, view, limbs, edge, grow);
        Pass(sb, view, limbs, inside, 0f);
        return true;
    }

    private void Pass(SpriteBatch sb, in Viewport view, Limb[] limbs, Color color, float grow)
    {
        float k = view.Scale * FarseerPhysics.ConvertUnits.ToDisplayUnits(1f);
        foreach (Limb limb in limbs)
        {
            if (limb.Removed || limb.IsSevered || limb.Hidden || limb.body is not { } body)
            {
                continue;
            }
            Vector2 center = view.ToScreen(body.DrawPosition);
            if (!view.Contains(center))
            {
                continue;
            }
            // The body turns counter-clockwise in the world (Y up); on screen (Y down) that is the opposite turn.
            float turn = body.DrawRotation;
            float radius = body.Radius * k, half;
            switch (body.BodyShape)
            {
                case PhysicsShape.Circle:
                    pen.Disc(sb, center, radius + grow, color);
                    break;
                case PhysicsShape.Rectangle:
                    pen.Box(sb, center, new Vector2(body.Width * k + 2f * grow, body.Height * k + 2f * grow), -turn, color);
                    break;
                case PhysicsShape.Capsule:
                    half = body.Height * k / 2f;
                    Capsule(sb, center, new Vector2(-MathF.Sin(turn), -MathF.Cos(turn)) * half, radius + grow, color);
                    break;
                case PhysicsShape.HorizontalCapsule:
                    half = body.Width * k / 2f;
                    Capsule(sb, center, new Vector2(MathF.Cos(turn), -MathF.Sin(turn)) * half, radius + grow, color);
                    break;
            }
        }
    }

    private void Capsule(SpriteBatch sb, Vector2 center, Vector2 halfAxis, float radius, Color color)
    {
        pen.Line(sb, center - halfAxis, center + halfAxis, color, radius * 2f, shadow: false);
        pen.Disc(sb, center - halfAxis, radius, color);
        pen.Disc(sb, center + halfAxis, radius, color);
    }
}
