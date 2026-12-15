using Barotrauma;

namespace Barohaka.Runtime;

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

    /// <summary>The camera offset the game set this tick, read before the camera moved (the operated item's offset).</summary>
    public float GameOffset { get; private set; }

    /// <summary>
    /// Raises the camera's cursor offset to at least <paramref name="floor"/> while the game has one (0 stops). The game
    /// sets it every tick before the camera moves, so it is raised in <see cref="BeforeMove"/>, after the game and before
    /// the camera reads it.
    /// </summary>
    public void RequestOffset(float floor) => offsetFloor = floor;

    /// <summary>Camera.MoveCamera prefix for the game screen's camera.</summary>
    public void BeforeMove(Camera cam)
    {
        GameOffset = cam.OffsetAmount;
        if (offsetFloor > 0f && cam.OffsetAmount > 0f)
        {
            cam.OffsetAmount = MathF.Max(cam.OffsetAmount, offsetFloor);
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
