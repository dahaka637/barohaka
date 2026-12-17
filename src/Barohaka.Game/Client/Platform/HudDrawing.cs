using Barohaka.Client.Presentation;
using Barohaka.Core.Layout;
using Barohaka.Core.Runtime;
using Barohaka.Core.Settings;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Platform;

/// <summary>
/// The mod's HUD each frame, in two phases (design §6.8): every drawer plans, the layout resolves once, every drawer
/// draws, each through the host. Owns the pen (released on stop) and the text cache (reset when the language or a
/// scale changes); sets the HUD's scale (the game's UI scale times the marks' size) and opacity.
/// </summary>
internal sealed class HudDrawing(FeatureHost host) : IDisposable
{
    private readonly List<Feature> drawers = [];
    private readonly HudFrame hud = new(new Pen(), new TextCache(), new HudLayout());
    private SpriteBatch? batch;
    private int textLayout;

    /// <summary>The frame the HUD draws with: its pen and text cache also serve what draws inside the game's own passes (the sonar).</summary>
    public HudFrame Frame => hud;

    public void Add(Feature feature)
    {
        if (feature is IHudDrawer)
        {
            drawers.Add(feature);
        }
    }

    /// <summary>Draws the frame into <paramref name="sb"/> with <paramref name="cam"/>.</summary>
    public void Draw(SpriteBatch sb, Camera cam, ModSettings settings)
    {
        (batch, hud.Camera) = (sb, cam);
        try
        {
            hud.Screen = new Rectangle(0, 0, GameMain.GraphicsWidth, GameMain.GraphicsHeight);
            hud.Scale = GUI.Scale * settings.Hud.Scale;
            hud.Now = Timing.TotalTime;
            hud.Pen.Scale = hud.Scale;
            hud.Pen.Opacity = settings.Hud.Opacity;
            int layout = TextCache.LayoutVersion(hud.Scale);
            if (layout != textLayout)
            {
                textLayout = layout;
                hud.Texts.Reset(GUIStyle.SmallFont);
            }
            hud.Layout.Clear();
            foreach (Feature feature in drawers)
            {
                host.Run(feature, hud, static (f, h) => ((IHudDrawer)f).Plan(h));
            }
            hud.Layout.Resolve(System.Numerics.Vector2.Zero, new System.Numerics.Vector2(hud.Screen.Width, hud.Screen.Height));
            foreach (Feature feature in drawers)
            {
                host.Run(feature, this, static (f, d) => ((IHudDrawer)f).Draw(d.batch!, d.hud));
            }
        }
        finally
        {
            batch = null;
        }
    }

    public void Dispose()
    {
        hud.Pen.Dispose();
    }
}
