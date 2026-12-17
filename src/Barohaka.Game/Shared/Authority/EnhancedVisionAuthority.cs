using Barohaka.Visor;
using Barohaka.World;
using Barotrauma;

namespace Barohaka.Authority;

/// <summary>
/// Enhanced vision where the game decides hits (docs/adr/0016): each player's game reports its smart vision; every tick
/// the buff goes to each player whose vision is on and who wears the visor, and away from every other character, so
/// taking the visor off, dying or leaving ends it at once. A change goes out with the character's next health update.
/// A bot has it while it wears the visor (it has no vision to switch on).
/// </summary>
internal sealed class EnhancedVisionAuthority(WorldFrame frame)
{
    private readonly Dictionary<object, bool> sights = [];
    private readonly Dictionary<Character, object> players = [];
    private readonly List<object> gone = [];

    /// <summary>A player's smart vision, as their game reported it.</summary>
    public void Heard(object player, bool on) => sights[player] = on;

    /// <summary>
    /// One tick: <paramref name="present"/> holds each player there now with their character (or none). What a player without
    /// a character reported goes (gone, dead and respawning, spectating): their game reports again for the next one.
    /// </summary>
    public void Update(IReadOnlyList<Viewer> present)
    {
        players.Clear();
        foreach (Viewer viewer in present)
        {
            if (viewer.Character is { } character)
            {
                players[character] = viewer.Key;
            }
        }
        gone.Clear();
        foreach (object reporter in sights.Keys)
        {
            if (!players.ContainsValue(reporter))
            {
                gone.Add(reporter);
            }
        }
        foreach (object reporter in gone)
        {
            sights.Remove(reporter);
        }
        foreach (Character character in frame.Characters)
        {
            bool sight = players.TryGetValue(character, out object? player) && sights.TryGetValue(player, out bool reported) && reported;
            bool holds = (sight || character.IsBot) && EnhancedVision.Holds(character, sight); // no visor lookup for every creature
            if (EnhancedVision.Reconcile(character, holds))
            {
                character.HealthUpdateInterval = 0f; // players see it with the next update
            }
        }
    }

    /// <summary>A new round: each player's game reports again for its new character, whose vision starts off.</summary>
    public void RoundChanged() => sights.Clear();

    /// <summary>Takes the buff from everyone: nothing it gave outlives it.</summary>
    public void Stop()
    {
        sights.Clear();
        foreach (Character character in frame.Characters)
        {
            if (EnhancedVision.Reconcile(character, on: false))
            {
                character.HealthUpdateInterval = 0f;
            }
        }
    }
}
