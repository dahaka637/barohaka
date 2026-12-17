using System.Runtime.CompilerServices;
using Barotrauma.Plugins;

namespace Barohaka.Platform;

/// <summary>The game's plugin services. The game finds the plugin by the assembly that asks, so the asking stays in this one.</summary>
internal static class Services
{
    /// <summary>The service, or null (with the reason in <paramref name="why"/>) when the game does not run this copy as a plugin.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T? Get<T>(out string? why) where T : class, IPluginService
    {
        try
        {
            why = null;
            return PluginServiceProvider.GetService<T>();
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            why = e.Message;
            return null;
        }
    }
}
