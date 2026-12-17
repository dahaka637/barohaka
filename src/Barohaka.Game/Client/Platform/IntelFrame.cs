using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.Platform;

/// <summary>Why the visor marks a character.</summary>
internal enum Suspicion : byte
{
    /// <summary>An escorted passenger or prisoner the mission set to turn on the crew.</summary>
    Rebel,
}

/// <summary>
/// What the visor knows beyond what is seen, published by the intelligence for the others: the characters it marks
/// (smart vision colours their outline apart) and the items it located for the missions (the map marks them). Filled
/// while smart vision is on, empty otherwise.
/// </summary>
internal sealed class IntelFrame
{
    public Dictionary<Character, Suspicion> Suspects { get; } = [];

    /// <summary>Items located for the missions: what to follow, its name, its kind's colour.</summary>
    public List<(Entity Anchor, string Label, Color Tint)> Marked { get; } = [];

    public Suspicion? Of(Character character) => Suspects.TryGetValue(character, out Suspicion suspicion) ? suspicion : null;

    public void Clear()
    {
        Suspects.Clear();
        Marked.Clear();
    }
}
