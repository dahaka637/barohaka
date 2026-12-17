using Barohaka.World;
using Barohaka.World.Contacts;
using Barohaka.World.Weapon;

namespace Barohaka.Gunnery;

/// <summary>
/// What solving a shot needs of one shooter: the reader of its weapon (and of the rounds it meets), the line of fire, the
/// body reader, the weapon read this tick and the delay before a command reaches the weapon. The player's aim has one;
/// every bot at a gun has its own.
/// </summary>
internal sealed class FireControl(WorldFrame frame)
{
    public readonly WeaponReader Reader = new();
    public readonly LineOfFire Fire = new(frame);
    public readonly BodyReader Bodies = new();

    /// <summary>The weapon read this tick.</summary>
    public WeaponState Weapon { get; set; }

    /// <summary>The network's round trip, seconds (0 where the game decides the shot: alone, or a bot on the server).</summary>
    public float LatencySeconds { get; set; }
}
