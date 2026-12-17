using Barohaka.Core.Runtime;
using Barotrauma;

namespace Barohaka.Client.Platform;

/// <summary>The cursor hook's side of the runtime (<see cref="Hooks.CursorHook"/>): each driver after the game set the controlled character's cursor.</summary>
internal sealed class CursorDrivers(FeatureHost host, Func<bool> alive)
{
    private readonly List<Feature> drivers = [];

    public void Add(Feature feature)
    {
        if (feature is ICursorDriver)
        {
            drivers.Add(feature);
        }
    }

    public void AfterCursor(Character character)
    {
        if (!alive())
        {
            return;
        }
        foreach (Feature driver in drivers)
        {
            host.Run(driver, character, static (f, c) => ((ICursorDriver)f).AfterCursor(c));
        }
    }
}
