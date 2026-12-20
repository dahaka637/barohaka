namespace Barohaka.Core.Runtime;

/// <summary>The Barohaka visor's rules (docs/adr/0014, 0016): what it gates and when its wearer has enhanced vision.</summary>
public static class VisorRules
{
    /// <summary>
    /// The vision's features run on the game screen while the visor is worn unbroken in an equipped slot; a game whose
    /// content has no visor (the mod's content not loaded) never locks them away. Off the game screen (the menus, the
    /// editors) the gate is shut: quitting mid-round fires no round hook, so its closing is what cleans up.
    /// </summary>
    public static bool GateOpen(bool playing, bool visorInGame, bool worn) => playing && (!visorInGame || worn);

    /// <summary>
    /// Enhanced vision, the visor's buff: the visor worn unbroken by someone alive, player or bot, smart vision on or off
    /// (smart vision is the night vision and its marks, nothing more).
    /// </summary>
    public static bool EnhancedVision(bool worn, bool alive) => worn && alive;
}
