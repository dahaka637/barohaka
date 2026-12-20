using Barohaka.Visor;
using Barohaka.World;
using Barotrauma;

namespace Barohaka.Authority;

/// <summary>
/// Enhanced vision where the game decides hits (docs/adr/0016): every tick the buff goes to each human wearing the visor,
/// player or bot, and away from every other character, so taking the visor off or dying ends it at once. A change goes
/// out with the character's next health update.
/// </summary>
internal sealed class EnhancedVisionAuthority(WorldFrame frame)
{
    /// <summary>One tick.</summary>
    public void Update()
    {
        foreach (Character character in frame.Characters)
        {
            bool holds = character.IsHuman && EnhancedVision.Holds(character); // only humans wear it: no visor lookup for every creature
            if (EnhancedVision.Reconcile(character, holds))
            {
                character.HealthUpdateInterval = 0f; // players see it with the next update
            }
        }
    }

    /// <summary>Takes the buff from everyone: nothing it gave outlives it.</summary>
    public void Stop()
    {
        foreach (Character character in frame.Characters)
        {
            if (EnhancedVision.Reconcile(character, on: false))
            {
                character.HealthUpdateInterval = 0f;
            }
        }
    }
}
