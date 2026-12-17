using Barotrauma;

namespace Barohaka.Client.Platform;

/// <summary>
/// The single owner of the camera's zoom-out limit (<c>Camera.MinZoom</c>). Modules request a limit while they need one;
/// the lowest active request applies, and the game's own value comes back when none is left. Two modules saving and
/// restoring the same property themselves left it wrong in the scenario (free camera inside the turret zoom).
/// </summary>
internal sealed class ZoomLimit
{
    private readonly Dictionary<string, float> requests = new(StringComparer.Ordinal);
    private float? gameValue;
    private float offsetFloor;
    private float offsetScale = 1f;
    private bool offsetChanged;

    /// <summary>The camera offset the game set this tick, read before the camera moved (the operated item's offset).</summary>
    public float GameOffset { get; private set; }

    /// <summary>
    /// Raises the camera's cursor offset to at least <paramref name="floor"/> while the game has one (0 stops). The game
    /// sets it every tick before the camera moves, so it is raised in <see cref="BeforeMove"/>, after the game and before
    /// the camera reads it.
    /// </summary>
    public void RequestOffset(float floor) => offsetFloor = floor;

    /// <summary>
    /// Multiplies the camera's cursor offset by <paramref name="scale"/> while the game has one (1 stops): the view reaches
    /// that much farther toward the cursor, and the game's zoom-out, which follows the offset, with it.
    /// </summary>
    public void RequestOffsetScale(float scale) => offsetScale = scale;

    /// <summary>Camera.MoveCamera prefix for the game screen's camera.</summary>
    public void BeforeMove(Camera cam)
    {
        GameOffset = cam.OffsetAmount;
        float offset = cam.OffsetAmount;
        if (offset > 0f)
        {
            offset = MathF.Max(offset, offsetFloor);
            offset *= MathF.Max(offsetScale, 1f);
        }
        offsetChanged = offset != cam.OffsetAmount;
        cam.OffsetAmount = offset;
    }

    /// <summary>
    /// Camera.MoveCamera postfix: the game's own offset back. The game eases it from its last value every tick, so a
    /// raised one left in place would be raised again on top of itself.
    /// </summary>
    public void AfterMove(Camera cam)
    {
        if (offsetChanged)
        {
            cam.OffsetAmount = GameOffset;
            offsetChanged = false;
        }
    }

    /// <summary>The game's own limit (captured before the first request).</summary>
    public float GameValue(Camera cam) => gameValue ?? cam.MinZoom;

    public void Request(string owner, float minZoom) => requests[owner] = minZoom;

    public void Release(string owner) => requests.Remove(owner);

    /// <summary>Drops every request and puts the game's value back now (Barohaka stopping).</summary>
    public void Restore(Camera cam)
    {
        requests.Clear();
        offsetFloor = 0f;
        offsetScale = 1f;
        if (offsetChanged)
        {
            cam.OffsetAmount = GameOffset;
            offsetChanged = false;
        }
        if (gameValue is { } original)
        {
            cam.MinZoom = original;
            gameValue = null;
        }
    }

    /// <summary>Applies the lowest request, or restores the game's value. Called once per tick after the modules ran.</summary>
    public void Apply(Camera cam)
    {
        if (requests.Count == 0)
        {
            if (gameValue is { } original)
            {
                // Ease back: the zoom setter clamps at once, so a sudden limit would snap the view in one frame. Keep the
                // limit at the current zoom while the game's own smoothing brings it back up.
                if (cam.Zoom < original - 1e-3f)
                {
                    cam.MinZoom = cam.Zoom;
                    return;
                }
                cam.MinZoom = original;
                gameValue = null;
            }
            return;
        }
        gameValue ??= cam.MinZoom;
        float lowest = float.MaxValue;
        foreach (float value in requests.Values)
        {
            lowest = MathF.Min(lowest, value);
        }
        cam.MinZoom = lowest;
    }
}
