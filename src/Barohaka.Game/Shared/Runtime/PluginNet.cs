using System.Runtime.CompilerServices;
using Barohaka.Diagnostics;
using Barotrauma;
using Barotrauma.Plugins;

namespace Barohaka.Runtime;

/// <summary>
/// The mod's messages over the game's own plugin networking (<c>Barotrauma.Plugins.IGameNetwork</c>, docs/adr/0016): they
/// travel tagged with the content package's hash, the same for the client's and the server's assembly, to the plugin the
/// same package loaded on the other side. A plugin with a client and a server part is synced in multiplayer, so a server
/// that has the mod runs this too. Only a copy the game's plugin loader runs has the service (the mod list's, which is the
/// one a server with the mod has its players run); for an installed copy <see cref="Network"/> is null.
/// </summary>
internal static class PluginNet
{
    /// <summary>The message kinds; the game takes one registration per plugin, made once per load of the assembly.</summary>
    internal enum Header : byte
    {
        /// <summary>A player's special vision, on or off (<see cref="SightMessage"/>).</summary>
        Sight = 0,
    }

    private static IGameNetwork? network;
    private static bool resolved;

    /// <summary>The service with the headers registered, or null when this copy is not run by the game's plugin loader.</summary>
    public static IGameNetwork? Network
    {
        get
        {
            if (!resolved)
            {
                resolved = true;
                network = Resolve();
            }
            return network;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)] // the service finds the plugin by the assembly calling it
    private static IGameNetwork? Resolve()
    {
        try
        {
            IGameNetwork service = PluginServiceProvider.GetService<IGameNetwork>();
            service.RegisterNetworkHeaders<Header>();
            return service;
        }
        catch (InvalidOperationException e)
        {
            Log.Info("network", $"the game's plugin networking is not this copy's ({e.Message})");
            return null;
        }
    }
}

/// <summary>A player's special vision, on or off: what only the player's own game knows and the server needs for enhanced vision.</summary>
internal struct SightMessage : INetSerializableStruct
{
    /// <summary>True while the special vision is on.</summary>
    [NetworkSerialize]
    public bool On { get; set; }
}
