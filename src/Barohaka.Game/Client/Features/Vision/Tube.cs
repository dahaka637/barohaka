using Barohaka.Client.Presentation;
using Barohaka.Core.Vision;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Vision;

/// <summary>
/// The tube, on the world's finished frame (lit, veiled, grained by the game), before the game shows it through its own
/// screen effects (blur, distortion), which so still apply. The frame is copied aside, drawn back, its brightness (the
/// game's monochrome shader) laid over it, the tube's noise added where it is dark, then amplified and toned mint.
/// <para>
/// The noise is an image intensifier's: at half resolution, drawn back smoothly, new every frame; three of the game's
/// grain noises multiplied make a fine dark grain with rare bright sparks. It stays only where no light falls but the
/// vision's own (the game's light map less the vision's ambient, steeply amplified, so even a little lamp light clears
/// it), added as light is to what is already lit (a screen blend), stronger the darker the player's surroundings.
/// </para>
/// And the eyepiece's soft vignette, drawn on the HUD.
/// </summary>
internal sealed class Tube : IDisposable
{
    /// <summary>The brightness of a colour, by the eye's sensitivity to each channel (the weights the game also uses).</summary>
    private static readonly Vector3 Luma = new(0.299f, 0.587f, 0.114f);

    /// <summary>The noise at its strongest (the player in the dark) and with the player in full light.</summary>
    private const float NoiseInDark = 0.5f, NoiseInLight = 0.3f;

    /// <summary>Light this little above the vision's ambient does not clear the noise; beyond it, doubled this many times.</summary>
    private const float LightSlack = 0.1f;
    private const int LightSteps = 1;

    private RenderTarget2D? frameCopy, noise;
    private Texture2D? vignette;

    public void Draw(GraphicsDevice graphics, SpriteBatch batch, Color ambient, float exposure)
    {
        if (GameMain.GameScreen.MonochromeEffect is not { } mono || graphics.GetRenderTargets() is not [{ RenderTarget: RenderTarget2D frame }])
        {
            return;
        }
        int width = frame.Width, height = frame.Height;
        RenderTarget2D copy = frameCopy = Target(graphics, frameCopy, width, height);
        var screen = new Rectangle(0, 0, width, height);
        graphics.SetRenderTarget(copy);
        Pass(batch, BlendState.Opaque, null, frame, screen, Color.White, SamplerState.PointClamp);
        RenderTarget2D? grains = null;
        if (GameMain.GameScreen.GrainEffect is { } grain && GameMain.LightManager.LightMap is { IsDisposed: false } lightMap)
        {
            grains = noise = Target(graphics, noise, Math.Max(width / 2, 1), Math.Max(height / 2, 1));
            var half = new Rectangle(0, 0, grains.Width, grains.Height);
            graphics.SetRenderTarget(grains);
            mono.Parameters["monoColor"].SetValue(Luma);
            Pass(batch, BlendState.Opaque, mono, lightMap, half, Color.White, SamplerState.LinearClamp);
            Pass(batch, ThemeBlends.Less, null, GUI.WhiteTexture, half, ThemeBlends.Grey(Vector3.Dot(ambient.ToVector3(), Luma) + LightSlack), SamplerState.PointClamp);
            for (int i = 0; i < LightSteps; i++)
            {
                Pass(batch, ThemeBlends.Gain, null, GUI.WhiteTexture, half, Color.White, SamplerState.PointClamp);
            }
            Pass(batch, ThemeBlends.Invert, null, GUI.WhiteTexture, half, Color.White, SamplerState.PointClamp);
            grain.Parameters["intensity"].SetValue(0f);
            grain.Parameters["grainColor"].SetValue(Vector4.One);
            for (int i = 0; i < 3; i++)
            {
                grain.Parameters["seed"].SetValue(Rand.Range(0.3f, 1f));
                Pass(batch, ThemeBlends.Multiply, grain, GUI.WhiteTexture, half, Color.White, SamplerState.PointClamp);
            }
        }
        graphics.SetRenderTarget(frame);
        Pass(batch, BlendState.Opaque, null, copy, screen, Color.White, SamplerState.PointClamp);
        mono.Parameters["monoColor"].SetValue(Luma);
        Pass(batch, ThemeBlends.Mix, mono, copy, screen, Color.White, SamplerState.PointClamp);
        if (grains is not null)
        {
            float lit = Math.Clamp((exposure - VisionRules.ShadowBelow) / (VisionRules.LitAbove - VisionRules.ShadowBelow), 0f, 1f);
            Pass(batch, ThemeBlends.Screen, null, grains, screen, ThemeBlends.Grey(MathHelper.Lerp(NoiseInDark, NoiseInLight, lit)), SamplerState.LinearClamp);
        }
        Pass(batch, ThemeBlends.Gain, null, GUI.WhiteTexture, screen, Theme.TubeGain, SamplerState.PointClamp);
        Pass(batch, ThemeBlends.Multiply, null, GUI.WhiteTexture, screen, Theme.TubeTone, SamplerState.PointClamp);
    }

    /// <summary>The eyepiece's soft edge over the screen (made once).</summary>
    public void Vignette(SpriteBatch batch, Rectangle screen) => batch.Draw(vignette ??= MakeVignette(batch.GraphicsDevice), screen, Color.White);

    public void Dispose()
    {
        frameCopy?.Dispose();
        noise?.Dispose();
        vignette?.Dispose();
        (frameCopy, noise, vignette) = (null, null, null);
    }

    /// <summary>A render target of this size kept from frame to frame (made again when the screen's size changes).</summary>
    public static RenderTarget2D Target(GraphicsDevice graphics, RenderTarget2D? target, int width, int height)
    {
        if (target is { IsDisposed: false } && target.Width == width && target.Height == height)
        {
            return target;
        }
        target?.Dispose();
        return new RenderTarget2D(graphics, width, height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
    }

    private void Pass(SpriteBatch batch, BlendState blend, Effect? effect, Texture2D texture, Rectangle to, Color color, SamplerState sampler)
    {
        batch.Begin(SpriteSortMode.Deferred, blend, sampler, DepthStencilState.None, null, effect);
        try
        {
            batch.Draw(texture, to, color);
        }
        finally
        {
            batch.End();
        }
    }

    /// <summary>Soft, dark toward the edge; premultiplied alpha.</summary>
    private static Texture2D MakeVignette(GraphicsDevice graphics)
    {
        const int Size = 256;
        var edge = new Color[Size * Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                float dx = (x + 0.5f) / Size * 2f - 1f, dy = (y + 0.5f) / Size * 2f - 1f;
                float t = Math.Clamp((MathF.Sqrt(dx * dx + dy * dy) - 0.75f) / 0.55f, 0f, 1f);
                edge[y * Size + x] = Theme.Shadow * (t * t * (3f - 2f * t) * 150f / 255f);
            }
        }
        var texture = new Texture2D(graphics, Size, Size);
        texture.SetData(edge);
        return texture;
    }
}
