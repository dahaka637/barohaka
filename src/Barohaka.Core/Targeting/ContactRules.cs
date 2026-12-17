using Barohaka.Core.Relations;
using Barohaka.Core.Settings;

namespace Barohaka.Core.Targeting;

/// <summary>Who the aim takes as a target, and when it lets one go.</summary>
public static class ContactRules
{
    /// <summary>Discovery interval, seconds: the game's lists are walked this often; known contacts are read every tick.</summary>
    public const double ScanInterval = 0.25;

    /// <summary>Contacts unseen for this long are forgotten, seconds.</summary>
    public const double ForgetAfter = 0.75;

    /// <summary>Contacts farther than this from a turret are ignored, metres.</summary>
    public const float MaxRange = 600f;

    /// <summary>Range considered for a held weapon, metres.</summary>
    public const float HandheldRange = 80f;

    /// <summary>True when any of the box from <paramref name="min"/> to <paramref name="max"/> is inside the view from <paramref name="viewMin"/> to <paramref name="viewMax"/>.</summary>
    public static bool InView(System.Numerics.Vector2 min, System.Numerics.Vector2 max, System.Numerics.Vector2 viewMin, System.Numerics.Vector2 viewMax) =>
        max.X >= viewMin.X && min.X <= viewMax.X && max.Y >= viewMin.Y && min.Y <= viewMax.Y;

    /// <summary>Smallest hit radius for a creature, metres (keeps tiny fish shootable on paper).</summary>
    public const float MinHitRadius = 0.25f;

    /// <summary>Whether a contact of <paramref name="relation"/> is a target under the settings' <paramref name="filter"/>.</summary>
    public static bool Accepts(Relation relation, TargetFilter filter) => relation == Relation.Hostile
        || relation == Relation.Neutral && filter != TargetFilter.Hostile
        || relation == Relation.Friendly && filter == TargetFilter.All;

    /// <summary>
    /// Down in the critical stage (vitality at or below zero, alive): no longer a target, unless it is the one the player
    /// fires at with the aimlock on it (<paramref name="keptWhileDown"/>), so a burst that knocks someone down does not see
    /// the aimlock jump to another until they are dead.
    /// </summary>
    public static bool Down(float vitality, int id, int keptWhileDown) => vitality <= 0f && id != keptWhileDown;

    /// <summary>A contact is let go when unseen for <see cref="ForgetAfter"/>, gone, dead, or down (<see cref="Down"/>).</summary>
    public static bool Forget(double lastSeen, double now, bool gone, bool dead, bool down) => now - lastSeen > ForgetAfter || gone || dead || down;
}
