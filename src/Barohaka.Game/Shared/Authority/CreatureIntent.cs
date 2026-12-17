using Barohaka.World;
using Barotrauma;

namespace Barohaka.Authority;

/// <summary>What a creature is after, as a category: never the identity of someone the client may not see.</summary>
internal enum IntentTarget : byte
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>The player.</summary>
    You,

    /// <summary>The player's own submarine (the team's, wherever the player is), or something on it.</summary>
    YourSubmarine,

    /// <summary>Someone or something else.</summary>
    Other,
}

/// <summary>A creature's state and target (the game's EnemyAIController), relative to a player.</summary>
internal static class CreatureIntent
{
    /// <summary>The game's AI state (its AIState as a byte) and what the creature is after; (0, None) for anyone not a creature.</summary>
    public static (byte State, IntentTarget Target) Of(Character creature, Character viewer)
    {
        if (creature.AIController is not EnemyAIController ai)
        {
            return (0, IntentTarget.None);
        }
        Entity? target = ai.TryGetAttackTarget(out Entity attacked) ? attacked : ai.SelectedAiTarget?.Entity;
        IntentTarget kind = target switch
        {
            null => IntentTarget.None,
            _ when target == viewer => IntentTarget.You,
            Submarine sub when WorldFrame.IsOwn(sub, viewer) => IntentTarget.YourSubmarine,
            _ when WorldFrame.IsOwn(target.Submarine, viewer) => IntentTarget.YourSubmarine,
            _ => IntentTarget.Other,
        };
        return ((byte)ai.State, kind);
    }
}
