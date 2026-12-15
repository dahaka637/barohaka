namespace Barohaka.Core.Aim;

/// <summary>
/// The turret view's extra zoom-out. At a turret the game zooms toward its limit by a weight of min(offset / 1000, 1),
/// where offset is the item's camera offset scaled by how far the cursor is from the centre (Camera.MoveCamera,
/// GetZoomAmount): zoom = lerp(default, limit, weight). Lowering the limit alone barely moves the view, because that weight
/// stays below 1 (a railgun's 750 → 0.75); the camera offset is raised to <see cref="FullOffset"/> so the weight reaches 1
/// at the screen edge, and the limit is set to the game's own farthest zoom divided by the factor.
/// </summary>
public static class TurretZoom
{
    /// <summary>Camera offset at which the game's zoom-out weight reaches 1, display units.</summary>
    public const float FullOffset = 1000f;

    /// <summary>The zoom limit giving a farthest view <paramref name="factor"/> times wider than the game's own.</summary>
    /// <param name="defaultZoom">Camera.DefaultZoom.</param>
    /// <param name="gameLimit">The game's own Camera.MinZoom.</param>
    /// <param name="gameOffset">The camera offset the game set for the operated item, display units.</param>
    /// <param name="factor">Chosen widening, above 1.</param>
    public static float Limit(float defaultZoom, float gameLimit, float gameOffset, float factor)
    {
        float weight = Math.Clamp(gameOffset / FullOffset, 0f, 1f);
        float gameFarthest = defaultZoom + (gameLimit - defaultZoom) * weight;
        return gameFarthest / factor;
    }
}
