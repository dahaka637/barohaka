using Barohaka.Core.Runtime;

namespace Barohaka.Client.Platform;

/// <summary>The GUI hook's side of the runtime (<see cref="Hooks.GuiHook"/>): each feature's widgets through the host, after the game's own.</summary>
internal sealed class GuiLayers(FeatureHost host, Func<bool> alive)
{
    private readonly List<Feature> layers = [];

    public void Add(Feature feature)
    {
        if (feature is IGuiLayer)
        {
            layers.Add(feature);
        }
    }

    public void Update()
    {
        if (!alive())
        {
            return;
        }
        foreach (Feature layer in layers)
        {
            host.Run(layer, 0, static (f, _) => ((IGuiLayer)f).AddToGuiUpdateList());
        }
    }
}
