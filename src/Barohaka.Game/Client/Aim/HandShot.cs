using Microsoft.Xna.Framework;

namespace Barohaka.Aim;

/// <summary>
/// A handheld weapon's line of fire where the fire-control path does not cover it (inside a submarine, or an instant-ray
/// weapon): from the muzzle along the barrel, an instant ray straight and a falling round along its curve, up to what the
/// shot meets first, and what that is. World display units; rebuilt by the aim module every tick while the player aims,
/// read by the HUD.
/// </summary>
internal sealed class HandShot
{
    public const int MaxPoints = 64;

    public readonly Vector2[] Points = new Vector2[MaxPoints];
    public int Count;
    public PathEnd End;

    /// <summary>True for a round that flies (drawn in dots), false for an instant ray (a line).</summary>
    public bool Curved;

    /// <summary>The round's blast where the shot ends, display units (0 without one), and whether it reaches the player.</summary>
    public float BlastRadius;
    public bool Danger;

    public bool Valid => Count >= 2;
}
