namespace Barohaka.Core.Resilience;

/// <summary>
/// When the mod list's copy goes away, whether the copy installed into the game takes over (docs/adr/0014): the mod list
/// decides, so only the player's own list counts, never a server's list put in its place for one session.
/// </summary>
public static class Handover
{
    /// <summary>
    /// True when the installed copy should start after the list copy stopped. <paramref name="playerListHasBarohaka"/> is
    /// what the player's own list (the game's backup while a server's list is in place) says, or null with no backup:
    /// then the list changed by the player's hand.
    /// </summary>
    public static bool HandsBack(bool exiting, bool? playerListHasBarohaka) => !exiting && playerListHasBarohaka != true;
}
