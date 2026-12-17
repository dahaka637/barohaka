using Barohaka.Core.Runtime;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Platform;

/// <summary>
/// The world hooks' side of the runtime (<see cref="Hooks.VisionHooks"/>): each call goes to every painter through the
/// host (its breaker, its timing), so a painter off, paused or throwing leaves the game to draw its own way. Allocates nothing.
/// </summary>
internal sealed class WorldPainting(FeatureHost host, Func<bool> alive, Action<string, string> warn)
{
    private readonly List<Feature> painters = [];
    private SpriteBatch? batch, lightMap;
    private GraphicsDevice? graphics;
    private Camera? cam;
    private Dictionary<Hull, Rectangle>? rooms;
    private bool deformed;

    public void Add(Feature feature)
    {
        if (feature is IWorldPainter)
        {
            painters.Add(feature);
        }
    }

    public void Warn(string area, string message) => warn(area, message);

    public void LevelBack()
    {
        foreach (Feature painter in Live())
        {
            host.Run(painter, 0, static (f, _) => ((IWorldPainter)f).AfterLevelBack());
        }
    }

    /// <summary>The batch RenderLightMap draws with, while it runs (null after): the rooms' fill goes into it.</summary>
    public void LightMap(SpriteBatch? spriteBatch) => lightMap = spriteBatch;

    /// <summary>The rooms' fill, inside RenderLightMap only (GetVisibleHulls is not called elsewhere, but a call outside it is left alone).</summary>
    public bool PaintRooms(Dictionary<Hull, Rectangle> visible)
    {
        if (lightMap is null)
        {
            return false;
        }
        (batch, rooms) = (lightMap, visible);
        bool painted = false;
        foreach (Feature painter in Live())
        {
            painted |= host.Ask(painter, this, static (f, p) => ((IWorldPainter)f).PaintRooms(p.batch!, p.rooms!));
        }
        (batch, rooms) = (null, null);
        return painted;
    }

    public bool PaintCharacters(SpriteBatch lightMap, Camera camera, bool deformedSprites)
    {
        (batch, cam, deformed) = (lightMap, camera, deformedSprites);
        bool painted = false;
        foreach (Feature painter in Live())
        {
            painted |= host.Ask(painter, this, static (f, p) => ((IWorldPainter)f).PaintCharacters(p.batch!, p.cam!, p.deformed));
        }
        (batch, cam) = (null, null);
        return painted;
    }

    public void BeforeWorld(GraphicsDevice device, SpriteBatch spriteBatch, Camera camera)
    {
        (graphics, batch, cam) = (device, spriteBatch, camera);
        foreach (Feature painter in Live())
        {
            host.Run(painter, this, static (f, p) => ((IWorldPainter)f).BeforeWorld(p.graphics!, p.batch!, p.cam!));
        }
        (graphics, batch, cam) = (null, null, null);
    }

    public void FrameDone(GraphicsDevice device, SpriteBatch spriteBatch)
    {
        (graphics, batch) = (device, spriteBatch);
        foreach (Feature painter in Live())
        {
            host.Run(painter, this, static (f, p) => ((IWorldPainter)f).FrameDone(p.graphics!, p.batch!));
        }
        (graphics, batch) = (null, null);
    }

    private List<Feature> Live() => alive() ? painters : NoPainters;

    private static readonly List<Feature> NoPainters = [];
}
