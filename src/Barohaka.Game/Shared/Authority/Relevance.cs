using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Authority;

/// <summary>
/// Whether the game sends a client a character's position: the mod never tells a client about anyone it would not see
/// anyway. A copy of the game's own rule (GameServer.ClientWriteIngame, 1.15.40.0: an enabled character within its
/// species' DisableDistance of the client's character or what it views, either side's view target counting; a spectator
/// from where it looks), whose helpers are private.
/// </summary>
internal static class Relevance
{
    /// <summary>True when the game sends <paramref name="other"/>'s position to the one at <paramref name="viewer"/> (or spectating at <paramref name="spectating"/>).</summary>
    public static bool Sees(Character? viewer, Vector2? spectating, Character other)
    {
        if (!other.Enabled)
        {
            return false;
        }
        if (other == viewer)
        {
            return true;
        }
        float limit = other.Params.DisableDistance * other.Params.DisableDistance;
        if (spectating is { } at)
        {
            return Shortest(at, other) < limit;
        }
        if (viewer is null)
        {
            return false;
        }
        float distance = Shortest(viewer.WorldPosition, other);
        if (viewer.ViewTarget is { } target && target != viewer)
        {
            distance = MathF.Min(distance, Shortest(target.WorldPosition, other));
        }
        return distance < limit;
    }

    private static float Shortest(Vector2 from, Character other)
    {
        float distance = Vector2.DistanceSquared(from, other.WorldPosition);
        if (other.ViewTarget is { } target && target != other)
        {
            distance = MathF.Min(distance, Vector2.DistanceSquared(from, target.WorldPosition));
        }
        return distance;
    }
}
