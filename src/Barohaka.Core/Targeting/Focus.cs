using System.Numerics;

namespace Barohaka.Core.Targeting;

/// <summary>Which target the aim looks after when nothing is locked: rules kept apart from the game so they are tested.</summary>
public static class Focus
{
    /// <summary>A handheld weapon's focus stays unless the nearest other target is this many times nearer the cursor.</summary>
    public const float Margin = 1.25f;

    /// <summary>And by this many pixels at least (1080p reference), so two close targets do not trade the focus every tick.</summary>
    public const float MarginPixels = 8f;

    /// <summary>
    /// True when the target in focus stays: it is still there, <paramref name="previous"/> pixels from the cursor, and the
    /// nearest other is not clearly nearer (<paramref name="nearest"/>).
    /// </summary>
    public static bool Keeps(float previous, float nearest) =>
        float.IsFinite(previous) && previous <= nearest * Margin + MarginPixels;

    /// <summary>
    /// How well a target suits the barrel when the player looks after none: the angle off the barrel's direction
    /// (0 straight ahead, 2 behind), plus distance over <paramref name="scale"/>, plus 1 when no shot reaches it. Lower is
    /// better.
    /// </summary>
    public static float BarrelScore(Vector2 barrel, Vector2 toward, float scale, bool shootable)
    {
        float length = toward.Length();
        if (length < 1e-3f)
        {
            return float.MaxValue;
        }
        return 1f - Vector2.Dot(toward / length, barrel) + length / scale + (shootable ? 0f : 1f);
    }
}
