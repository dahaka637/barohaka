using Barotrauma;

namespace Barohaka.Intel;

/// <summary>Why the visor marks a character.</summary>
internal enum Suspicion
{
    /// <summary>An escorted passenger or prisoner the mission set to turn on the crew.</summary>
    Rebel,

    /// <summary>One of the round's traitors, as the server told it.</summary>
    Traitor,
}

/// <summary>
/// What the visor knows beyond what is seen, shared with the other modules: the characters it marks (smart vision
/// colours their outline apart). Filled by <see cref="IntelModule"/> while smart vision is on, empty otherwise.
/// </summary>
internal sealed class Briefing
{
    public Dictionary<Character, Suspicion> Suspects { get; } = [];

    public Suspicion? Of(Character character) => Suspects.TryGetValue(character, out Suspicion suspicion) ? suspicion : null;
}
