using Barohaka.Client.Presentation;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Vision;

/// <summary>
/// The beings' outlines: a thin line along each one's real shape with a soft glow and no fill, over everything, walls
/// included. Before the world is drawn, each being is drawn by the game itself through its solid-colour shaders into an
/// image of silhouettes (the brightest colour wins where they overlap); the edge is that image spread a pixel each way,
/// itself erased, around the beings only (nine passes over the whole screen to outline a few small figures cost most of
/// the vision's GPU time). On the HUD the edge is added once more with its glow. Two images, kept across frames.
/// </summary>
internal sealed class Outlines : IDisposable
{
    /// <summary>The outline's thickness in pixels at 1080 lines (thicker on taller screens).</summary>
    private const int Edge = 1;

    /// <summary>Each of the eight one-pixel copies of the edge around it, at this strength: the glow.</summary>
    private const float Glow = 0.2f;

    private RenderTarget2D? silhouettes, edges;
    private Rectangle area;
    private bool ready;

    /// <summary>Makes the images, after LightManager.UpdateObstructVision (the screen holds nothing yet).</summary>
    public void Prepare(GraphicsDevice graphics, SpriteBatch batch, Camera cam, Beings beings, double now)
    {
        ready = false;
        if (Character.Controlled is null || beings.List.Count == 0 || GUI.DisableHUD || GameMain.LightManager.SolidColorEffect is not { } solid)
        {
            return;
        }
        int width = GameMain.GraphicsWidth, height = GameMain.GraphicsHeight;
        silhouettes = Tube.Target(graphics, silhouettes, width, height);
        edges = Tube.Target(graphics, edges, width, height);
        RenderTargetBinding[] saved = graphics.GetRenderTargets();
        Effect? deform = DeformableSprite.Effect;
        bool begun = false;
        try
        {
            graphics.SetRenderTarget(silhouettes);
            graphics.Clear(Color.Transparent);
            solid.CurrentTechnique = solid.Techniques["SolidColor"];
            EffectParameter solidColor = solid.Parameters["color"];
            if (deform is not null)
            {
                deform.CurrentTechnique = deform.Techniques["DeformShaderSolidColor"];
            }
            // Deformable limbs draw straight to the device with its current blend: the same one as the batches.
            graphics.BlendState = ThemeBlends.Max;
            // One batch per being, deferred as the game's own highlight draws characters (a deformable limb draws itself
            // at once with its own shader, which must not disturb a batch in progress); the colour is read at End.
            foreach (Character being in beings.List)
            {
                if (being.Removed || !being.Enabled)
                {
                    continue;
                }
                Vector4 color = beings.ColorOf(being, now);
                solidColor.SetValue(color);
                if (deform is not null)
                {
                    deform.Parameters["solidColor"].SetValue(color);
                    deform.CurrentTechnique.Passes[0].Apply();
                }
                batch.Begin(SpriteSortMode.Deferred, ThemeBlends.Max, SamplerState.LinearWrap, null, null, solid, cam.Transform);
                begun = true;
                being.Draw(batch, cam);
                begun = false; // before End: a batch whose End throws is already ended, and a second End would skip the cleanup
                batch.End();
            }
            int edge = Math.Max(Edge, (int)MathF.Round(height / 1080f * Edge));
            area = Area(beings.List, cam, Math.Max(edge * 2 + 4, (int)(160f * cam.Zoom)), width, height);
            graphics.SetRenderTarget(edges);
            graphics.Clear(Color.Transparent);
            if (area.IsEmpty)
            {
                return;
            }
            batch.Begin(SpriteSortMode.Deferred, ThemeBlends.Max, SamplerState.PointClamp, null, null);
            begun = true;
            foreach (Point direction in ThemeBlends.Spread)
            {
                batch.Draw(silhouettes, new Rectangle(area.X + direction.X * edge, area.Y + direction.Y * edge, area.Width, area.Height), area, Color.White);
            }
            begun = false;
            batch.End();
            batch.Begin(SpriteSortMode.Deferred, ThemeBlends.Erase, SamplerState.PointClamp, null, null);
            begun = true;
            batch.Draw(silhouettes, area, area, Color.White);
            begun = false;
            batch.End();
            ready = true;
        }
        finally
        {
            if (begun)
            {
                batch.End();
            }
            if (deform is not null)
            {
                deform.CurrentTechnique = deform.Techniques["DeformShader"];
            }
            graphics.SetRenderTargets(saved);
        }
    }

    /// <summary>
    /// The edge with its glow over the HUD's batch: the game's batch is set aside for an added blend of our own, then begun
    /// again exactly as the game begins it (GameScreen.Draw). Added light scales every channel (the game's Color * float
    /// would scale the alpha alone, which an added blend ignores).
    /// </summary>
    public void Compose(SpriteBatch batch)
    {
        if (!ready || edges is null)
        {
            return;
        }
        batch.End();
        bool begun = false;
        try
        {
            Color glow = ThemeBlends.Grey(Glow, alpha: null);
            batch.Begin(SpriteSortMode.Deferred, ThemeBlends.Add, SamplerState.PointClamp, null, null);
            begun = true;
            foreach (Point direction in ThemeBlends.Spread)
            {
                batch.Draw(edges, new Rectangle(area.X + direction.X, area.Y + direction.Y, area.Width, area.Height), area, glow);
            }
            batch.Draw(edges, area, area, Color.White);
            begun = false;
            batch.End();
        }
        finally
        {
            if (begun)
            {
                batch.End(); // the game's own batch must begin again on an ended one
            }
            batch.Begin(SpriteSortMode.Deferred, null, GUI.SamplerState, null, GameMain.ScissorTestEnable);
        }
    }

    public void Forget() => ready = false;

    /// <summary>Full-screen images (tens of megabytes at high resolutions): made again when next needed.</summary>
    public void Dispose()
    {
        silhouettes?.Dispose();
        edges?.Dispose();
        silhouettes = edges = null;
        ready = false;
    }

    /// <summary>The part of the screen the beings can cover (every limb with its reach, held items within <paramref name="pad"/>), clamped; empty when none is on it.</summary>
    private static Rectangle Area(List<Character> beings, Camera cam, int pad, int width, int height)
    {
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        foreach (Character being in beings)
        {
            if (being.Removed || !being.Enabled)
            {
                continue;
            }
            foreach (Limb limb in being.AnimController.Limbs)
            {
                if (limb.Removed || limb.Hidden)
                {
                    continue;
                }
                Vector2 at = cam.WorldToScreen(limb.WorldPosition);
                float reach = MathF.Max((limb.body?.GetMaxExtent() ?? 0.3f) * 100f * cam.Zoom, 4f);
                (minX, minY) = (MathF.Min(minX, at.X - reach), MathF.Min(minY, at.Y - reach));
                (maxX, maxY) = (MathF.Max(maxX, at.X + reach), MathF.Max(maxY, at.Y + reach));
            }
        }
        if (minX > maxX)
        {
            return Rectangle.Empty;
        }
        int left = Math.Clamp((int)MathF.Floor(minX) - pad, 0, width), top = Math.Clamp((int)MathF.Floor(minY) - pad, 0, height);
        int right = Math.Clamp((int)MathF.Ceiling(maxX) + pad, 0, width), bottom = Math.Clamp((int)MathF.Ceiling(maxY) + pad, 0, height);
        return right > left && bottom > top ? new Rectangle(left, top, right - left, bottom - top) : Rectangle.Empty;
    }
}
