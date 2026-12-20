using System.Text.Json;
using System.Text.Json.Serialization;

namespace Barohaka.Core.Settings;

/// <summary>Prediction and the aimlock (it works only with smart vision on; the network delay and weak points always count).</summary>
public sealed class AimSettings
{
    /// <summary>Zoom-out factors offered while operating a turret (1 = the game's own limit).</summary>
    public static readonly float[] WeaponZoomSteps = [1f, 1.25f, 1.5f, 2f, 4f];

    /// <summary>Factors offered for <see cref="HandZoom"/> (1 = the game's own).</summary>
    public static readonly float[] HandZoomSteps = [1f, 1.25f, 1.5f, 2f, 2.5f];

    /// <summary>The <see cref="HandZoom"/> a new profile starts with.</summary>
    public const float DefaultHandZoom = 1.5f;

    /// <summary>Radii offered for <see cref="LockRadius"/>, reference pixels.</summary>
    public static readonly float[] LockRadiusSteps = [60f, 90f, 120f, 160f, 200f, 260f, 320f];

    /// <summary>The lock area a setting starts at (and falls back to), reference pixels.</summary>
    public const float DefaultLockRadius = 120f;

    /// <summary>Shows lead markers and the trajectory while operating a weapon.</summary>
    public bool Predict { get; set; } = true;

    /// <summary>
    /// The lock is on by itself whenever it can work (smart vision on, a weapon it guides in hand); its key then does
    /// nothing. Off by default: the key switches it on and off.
    /// </summary>
    public bool LockAlwaysOn { get; set; }

    /// <summary>Key or mouse button that toggles the lock.</summary>
    public string LockBinding { get; set; } = "Mouse4";

    /// <summary>Draws the barrel's current trajectory.</summary>
    public bool ShowTrajectory { get; set; } = true;

    /// <summary>Corner brackets on hostile contacts while aiming without smart vision.</summary>
    public bool Brackets { get; set; } = true;

    /// <summary>How much farther the camera may zoom out while operating a turret, over the game's own (upgrades included).</summary>
    public float WeaponZoom { get; set; } = 1f;

    /// <summary>How much farther the view reaches while aiming a hand weapon: the game's aim offset for it times this.</summary>
    public float HandZoom { get; set; } = DefaultHandZoom;

    /// <summary>
    /// The lock's area around the cursor with a hand weapon, reference pixels (1080p): a target inside it is taken, one out
    /// of it let go. The cursor on a body, or on the path from it to its lead, is always inside.
    /// </summary>
    public float LockRadius { get; set; } = DefaultLockRadius;

    /// <summary>The lock's area at a turret, as <see cref="LockRadius"/>.</summary>
    public float TurretLockRadius { get; set; } = DefaultLockRadius;

    /// <summary>How far the aim predicts and locks: as far as the round reaches, or only targets in sight (on screen).</summary>
    public PredictionReach Reach { get; set; }

    /// <summary>When a hand weapon's infrared laser shows: always, only through smart vision, or never.</summary>
    public LaserMode Laser { get; set; }

    /// <summary>Who the aim marks, guides and follows.</summary>
    public TargetFilter Targets { get; set; } = TargetFilter.Hostile;

    /// <summary>Keys this version does not read, written back as they were.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>Overlay look and marks.</summary>
public sealed class HudSettings
{
    /// <summary>Limits of <see cref="Scale"/> and <see cref="Opacity"/>.</summary>
    public const float MinScale = 0.6f, MaxScale = 2f, MinOpacity = 0.2f;

    /// <summary>Size of overlay marks relative to the game's UI scale.</summary>
    public float Scale { get; set; } = 1f;

    /// <summary>Opacity of overlay marks.</summary>
    public float Opacity { get; set; } = 1f;

    /// <summary>Edge arrows toward nearby threats outside the screen.</summary>
    public bool ThreatArrows { get; set; } = true;

    /// <summary>Short fading trails of the rounds in flight, in their shooter's colour.</summary>
    public bool Tracers { get; set; } = true;

    /// <summary>Warnings over armed grenades (time left, blast reach) and the predicted path of a throw being aimed.</summary>
    public bool Grenades { get; set; } = true;

    /// <summary>With smart vision on, a faint mark over the closed part of every door and hatch in view. Off by default.</summary>
    public bool Doors { get; set; }

    /// <summary>Keys this version does not read, written back as they were.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>Sonar overlay.</summary>
public sealed class SonarSettings
{
    /// <summary>Draws contacts, terrain and hazards over the sonar display.</summary>
    public bool Enhanced { get; set; } = true;

    /// <summary>How far the wheel widens the sonar past the instrument's own range, metres (100-2000).</summary>
    public float RangeMeters { get; set; } = 1000f;

    /// <summary>Keys this version does not read, written back as they were.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>Tactical map.</summary>
public sealed class MapSettings
{
    /// <summary>Radii the map cycles through, metres.</summary>
    public static readonly float[] RangesMeters = [15f, 40f, 120f, 400f];

    /// <summary>Open or closed (remembered between sessions).</summary>
    public bool Visible { get; set; }

    /// <summary>Index into <see cref="RangesMeters"/>.</summary>
    public int RangeIndex { get; set; } = 1;

    /// <summary>Where it sits.</summary>
    public ScreenCorner Corner { get; set; } = ScreenCorner.TopRight;

    /// <summary>Key that opens and closes the map.</summary>
    public string ToggleBinding { get; set; } = "M";

    /// <summary>Key that cycles the map's range.</summary>
    public string RangeBinding { get; set; } = "N";

    /// <summary>Keys this version does not read, written back as they were.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>The 2.0.x kept two of its keys in its free camera's section; they stay there so either version reads the other's file.</summary>
public sealed class CameraSettings
{
    /// <summary>Key that opens the quick options (F4).</summary>
    public string ToggleBinding { get; set; } = "F4";

    /// <summary>Key that turns smart vision on and off (F: free in the game's own bindings; B opens the chat box).</summary>
    public string SightBinding { get; set; } = "F";

    /// <summary>Keys this version does not read (the free camera's own), written back as they were.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>When a hand weapon's infrared laser shows.</summary>
public enum LaserMode
{
    /// <summary>With smart vision on or off.</summary>
    Both,

    /// <summary>Only through smart vision.</summary>
    Vision,

    /// <summary>Never.</summary>
    Off,
}

/// <summary>What a <see cref="LaserMode"/> means.</summary>
public static class LaserModes
{
    /// <summary>Whether the laser shows in this mode with smart vision on or off.</summary>
    public static bool Shows(this LaserMode mode, bool smartVision) => mode == LaserMode.Both || mode == LaserMode.Vision && smartVision;
}

/// <summary>How far the aim predicts and locks.</summary>
public enum PredictionReach
{
    /// <summary>Every target a round reaches, on screen or not (off screen through its marker at the screen's edge).</summary>
    Projectile,

    /// <summary>Only targets in sight: some of them on screen.</summary>
    Sight,
}

/// <summary>Who the aim takes as a target.</summary>
public enum TargetFilter
{
    /// <summary>Hostiles only.</summary>
    Hostile,

    /// <summary>Hostiles and neutrals (outpost people, traders, passive creatures), never the own crew or allies.</summary>
    HostileAndNeutral,

    /// <summary>Everyone but the player (allies too: for testing, sparring).</summary>
    All,
}

/// <summary>Corners of the screen.</summary>
public enum ScreenCorner
{
    /// <summary>Top left.</summary>
    TopLeft,

    /// <summary>Top right.</summary>
    TopRight,

    /// <summary>Bottom left.</summary>
    BottomLeft,

    /// <summary>Bottom right.</summary>
    BottomRight,
}
