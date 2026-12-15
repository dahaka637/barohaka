using Barohaka.Core.Settings;
using Barohaka.Input;
using Barohaka.Localization;
using Barohaka.Runtime;
using Barohaka.Tactical;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Rendering;

/// <summary>Smart vision's passes inside the game's own drawing (run by the runtime through the module host): the ambient light, the light map's beings, the outlines, the tube on the finished frame, the eyepiece's vignette.</summary>
internal sealed partial class VisionModule
{
    /// <summary>Level.DrawBack postfix: the smart vision's ambient light over the one the level just set.</summary>
    internal static void ApplyAmbient()
    {
        if (AmbientOverride is { } color)
        {
            GameMain.LightManager.AmbientLight = color;
        }
    }

    /// <summary>
    /// The light map's character pass (RenderLightMap's DrawCharacters) under smart vision; false otherwise, and the game's
    /// own runs. The game paints each character inside a room in the room's ambient light (black unless the map maker set
    /// one) and its held items black, before lamps add on top, so characters hide the light sprites behind them. Smart
    /// vision lights the rooms, so a character left black would stand dark in a lit room: every character is painted in
    /// the vision's light instead (held items in the solid pass only: the other has no solid shader), and the outlines
    /// mark the beings over their own look.
    /// </summary>
    internal static bool PaintCharacters(SpriteBatch spriteBatch, Camera cam, bool deformed)
    {
        if (active is null || AmbientOverride is not { } light)
        {
            return false;
        }
        Character? focused = Character.Controlled?.FocusedCharacter;
        foreach (Character character in Character.CharacterList)
        {
            // The game's own filter: inside a room, shown, and not the one under the cursor (it is highlighted).
            if (character.CurrentHull is null || !character.Enabled || !character.IsVisible || character.InvisibleTimer > 0f || character == focused)
            {
                continue;
            }
            foreach (Limb limb in character.AnimController.Limbs)
            {
                if (deformed != (limb.DeformSprite == null))
                {
                    limb.Draw(spriteBatch, cam, light);
                }
            }
            if (!deformed)
            {
                foreach (Item held in character.HeldItems)
                {
                    held.Draw(spriteBatch, editing: false, back: true, overrideColor: light);
                }
            }
        }
        return true;
    }

    /// <summary>
    /// LightManager.UpdateObstructVision postfix: the beings' silhouettes and their edge, drawn into images of their own
    /// before the world is (the game switches render targets right after, so the screen holds nothing yet). Each being is
    /// drawn by the game itself (<see cref="Character.Draw"/>) through its solid-colour shaders, in its relation's colour;
    /// the edge is the silhouettes spread a few pixels in eight directions (the brightest pixel kept), minus the silhouettes.
    /// </summary>
    internal static void PrepareOutlines(GraphicsDevice graphics, SpriteBatch spriteBatch, Camera cam)
    {
        VisionModule? vision = active;
        if (vision is null || !vision.applied || AmbientOverride is null)
        {
            return;
        }
        vision.outlinesReady = false;
        Character? me = Character.Controlled;
        if (me is null || vision.beings.Count == 0 || GUI.DisableHUD || GameMain.LightManager.SolidColorEffect is not { } solid)
        {
            return;
        }
        int width = GameMain.GraphicsWidth, height = GameMain.GraphicsHeight;
        if (vision.silhouettes is null || vision.silhouettes.Width != width || vision.silhouettes.Height != height || vision.silhouettes.IsDisposed)
        {
            vision.silhouettes?.Dispose();
            vision.edges?.Dispose();
            vision.silhouettes = new RenderTarget2D(graphics, width, height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
            vision.edges = new RenderTarget2D(graphics, width, height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        }
        RenderTargetBinding[] saved = graphics.GetRenderTargets();
        Effect? deform = DeformableSprite.Effect;
        bool begun = false;
        try
        {
            graphics.SetRenderTarget(vision.silhouettes);
            graphics.Clear(Color.Transparent);
            solid.CurrentTechnique = solid.Techniques["SolidColor"];
            EffectParameter solidColor = solid.Parameters["color"];
            if (deform is not null)
            {
                deform.CurrentTechnique = deform.Techniques["DeformShaderSolidColor"];
            }
            // Deformable limbs draw straight to the device with its current blend: the same one as the batches.
            graphics.BlendState = MaxBlend;
            // One batch per being, deferred as the game's own highlight draws characters (a deformable limb draws itself
            // straight away with its own shader, which must not disturb a batch in progress); the colour is read at End.
            // Overlapping limbs keep their colour (the brightest wins) instead of adding up toward white.
            foreach (Character being in vision.beings)
            {
                if (being.Removed || !being.Enabled)
                {
                    continue;
                }
                // A cooling body's grey dims while its silhouette stays whole, so its inside is still erased from the edge
                // (the game's Color * float would scale the alpha alone).
                Vector4 color = being.IsDead ? new Vector4(Dead.ToVector3() * MathHelper.Lerp(1f, ColdTrace, vision.Cold(being)), 1f) : vision.RelationColor(me, being).ToVector4();
                solidColor.SetValue(color);
                if (deform is not null)
                {
                    deform.Parameters["solidColor"].SetValue(color);
                    deform.CurrentTechnique.Passes[0].Apply();
                }
                spriteBatch.Begin(SpriteSortMode.Deferred, MaxBlend, SamplerState.LinearWrap, null, null, solid, cam.Transform);
                begun = true;
                being.Draw(spriteBatch, cam);
                spriteBatch.End();
                begun = false;
            }

            // The edge: the silhouettes spread a pixel or so each way (the brightest wins, colours stay), themselves erased.
            // Only around the beings: nine passes over the whole screen to outline a few small figures cost most of the GPU
            // time of the vision.
            int edge = Math.Max(Edge, (int)MathF.Round(height / 1080f * Edge));
            Rectangle area = BeingsArea(vision.beings, cam, Math.Max(edge * 2 + 4, (int)(160f * cam.Zoom)), width, height);
            vision.outlineArea = area;
            graphics.SetRenderTarget(vision.edges);
            graphics.Clear(Color.Transparent);
            if (area.IsEmpty)
            {
                return;
            }
            spriteBatch.Begin(SpriteSortMode.Deferred, MaxBlend, SamplerState.PointClamp, null, null);
            begun = true;
            foreach (Point direction in Spread)
            {
                spriteBatch.Draw(vision.silhouettes, new Rectangle(area.X + direction.X * edge, area.Y + direction.Y * edge, area.Width, area.Height), area, Color.White);
            }
            spriteBatch.End();
            spriteBatch.Begin(SpriteSortMode.Deferred, EraseBlend, SamplerState.PointClamp, null, null);
            spriteBatch.Draw(vision.silhouettes, area, area, Color.White);
            spriteBatch.End();
            begun = false;
            vision.outlinesReady = true;
        }
        finally
        {
            if (begun)
            {
                spriteBatch.End();
            }
            if (deform is not null)
            {
                deform.CurrentTechnique = deform.Techniques["DeformShader"];
            }
            graphics.SetRenderTargets(saved);
        }
    }

    /// <summary>
    /// The part of the screen the beings can cover (every limb with its reach, held items within
    /// <paramref name="pad"/>), clamped to the screen; empty when none is on it.
    /// </summary>
    private static Rectangle BeingsArea(List<Character> beings, Camera cam, int pad, int width, int height)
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
                minX = MathF.Min(minX, at.X - reach);
                minY = MathF.Min(minY, at.Y - reach);
                maxX = MathF.Max(maxX, at.X + reach);
                maxY = MathF.Max(maxY, at.Y + reach);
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

    /// <summary>
    /// The tube, on the world's finished frame (lit, veiled, grained by the game), bound as the render target when the
    /// game's DrawMap gets here and before it shows the frame through its own screen effects (blur, distortion), which so
    /// still apply. The frame is copied aside, drawn back, its brightness (the game's monochrome shader) laid over it, the
    /// tube's noise added where it is dark, then amplified and toned. Binding the frame again may clear it (its contents
    /// are not kept): it is redrawn in full.
    /// <para>
    /// The noise is an image intensifier's: at half the screen's resolution, drawn back smoothly (soft grains, not
    /// pixels), new every frame. Three independent noises (the game's grain shader) multiplied make a fine dark grain with
    /// rare bright sparks. It stays only where no light falls but the vision's own: the game's light map (how much light
    /// reaches each point of the screen, whatever the colour of what it falls on) less the vision's ambient, steeply
    /// amplified, so even a little lamp light clears it and lit places stand out; and it is added as light is to what is
    /// already lit (a screen blend: times one minus the picture). How strong it is follows the light where the player
    /// stands (as a tube's gain rises in the dark).
    /// </para>
    /// </summary>
    internal static void Tube(GraphicsDevice graphics, SpriteBatch spriteBatch)
    {
        if (active is not { applied: true } vision || AmbientOverride is null || GameMain.GameScreen.MonochromeEffect is not { } mono
            || graphics.GetRenderTargets() is not [{ RenderTarget: RenderTarget2D frame }])
        {
            return;
        }
        int width = frame.Width, height = frame.Height;
        RenderTarget2D copy = vision.frameCopy = Target(graphics, vision.frameCopy, width, height);
        var screen = new Rectangle(0, 0, width, height);
        graphics.SetRenderTarget(copy);
        Pass(BlendState.Opaque, null, frame, screen, Color.White, SamplerState.PointClamp);

        Effect? grain = GameMain.GameScreen.GrainEffect;
        RenderTarget2D? noise = null;
        if (grain is not null && GameMain.LightManager.LightMap is { IsDisposed: false } lightMap && AmbientOverride is { } ambient)
        {
            noise = vision.noise = Target(graphics, vision.noise, Math.Max(width / 2, 1), Math.Max(height / 2, 1));
            var half = new Rectangle(0, 0, noise.Width, noise.Height);
            graphics.SetRenderTarget(noise);
            // Where lamps add light: the light map's brightness less the vision's ambient (and a little slack), amplified
            // until a little light counts in full; turned over, it is where the noise stays.
            mono.Parameters["monoColor"].SetValue(Luma);
            Pass(BlendState.Opaque, mono, lightMap, half, Color.White, SamplerState.LinearClamp);
            float own = Vector3.Dot(ambient.ToVector3(), Luma) + LightSlack;
            Pass(LessBlend, null, GUI.WhiteTexture, half, new Color(own, own, own, 1f), SamplerState.PointClamp);
            for (int i = 0; i < LightSteps; i++)
            {
                Pass(GainBlend, null, GUI.WhiteTexture, half, Color.White, SamplerState.PointClamp);
            }
            Pass(InvertBlend, null, GUI.WhiteTexture, half, Color.White, SamplerState.PointClamp);
            grain.Parameters["intensity"].SetValue(0f);
            grain.Parameters["grainColor"].SetValue(Vector4.One);
            for (int i = 0; i < 3; i++)
            {
                grain.Parameters["seed"].SetValue(Rand.Range(0.3f, 1f));
                Pass(MultiplyBlend, grain, GUI.WhiteTexture, half, Color.White, SamplerState.PointClamp);
            }
        }

        graphics.SetRenderTarget(frame);
        Pass(BlendState.Opaque, null, copy, screen, Color.White, SamplerState.PointClamp);
        mono.Parameters["monoColor"].SetValue(Luma);
        Pass(MixBlend, mono, copy, screen, Color.White, SamplerState.PointClamp);
        if (noise is not null)
        {
            float lit = Math.Clamp((vision.shownExposure - ShadowBelow) / (LitAbove - ShadowBelow), 0f, 1f);
            float strength = MathHelper.Lerp(NoiseInDark, NoiseInLight, lit);
            Pass(ScreenBlend, null, noise, screen, new Color(strength, strength, strength, 1f), SamplerState.LinearClamp);
        }
        Pass(GainBlend, null, GUI.WhiteTexture, screen, Gain, SamplerState.PointClamp);
        Pass(MultiplyBlend, null, GUI.WhiteTexture, screen, Tone, SamplerState.PointClamp);

        void Pass(BlendState blend, Effect? effect, Texture2D texture, Rectangle to, Color color, SamplerState sampler)
        {
            spriteBatch.Begin(SpriteSortMode.Deferred, blend, sampler, DepthStencilState.None, null, effect);
            try
            {
                spriteBatch.Draw(texture, to, color);
            }
            finally
            {
                spriteBatch.End();
            }
        }
    }

    /// <summary>A render target of this size kept from frame to frame (made again when the screen's size changes).</summary>
    private static RenderTarget2D Target(GraphicsDevice graphics, RenderTarget2D? target, int width, int height)
    {
        if (target is { IsDisposed: false } && target.Width == width && target.Height == height)
        {
            return target;
        }
        target?.Dispose();
        return new RenderTarget2D(graphics, width, height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
    }

    /// <summary>The vignette (soft, dark toward the edge), made once; premultiplied alpha.</summary>
    private void EnsureVignette()
    {
        if (vignette is not null)
        {
            return;
        }
        const int Size = 256;
        var edge = new Color[Size * Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                float dx = (x + 0.5f) / Size * 2f - 1f, dy = (y + 0.5f) / Size * 2f - 1f;
                float r = MathF.Sqrt(dx * dx + dy * dy);
                float t = Math.Clamp((r - 0.75f) / 0.55f, 0f, 1f);
                int alpha = (int)(t * t * (3f - 2f * t) * 150f);
                edge[y * Size + x] = new Color(0, 0, 0, alpha);
            }
        }
        vignette = new Texture2D(GameMain.Instance.GraphicsDevice, Size, Size);
        vignette.SetData(edge);
    }
}
