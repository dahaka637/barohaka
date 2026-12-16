namespace Barohaka.Core.Settings;

/// <summary>
/// Everything the player can change, persisted as JSON in the game's ModData folder. Missing or invalid values fall back to
/// these defaults (<see cref="Normalize"/>); <see cref="Schema"/> lets later versions migrate old files.
/// </summary>
public sealed class BarohakaSettings
{
    /// <summary>Schema written by this version.</summary>
    public const int CurrentSchema = 1;

    /// <summary>Schema of the file this came from.</summary>
    public int Schema { get; set; } = CurrentSchema;

    /// <summary>Module switches and language.</summary>
    public GeneralSettings General { get; set; } = new();

    /// <summary>Prediction and lock.</summary>
    public AimSettings Aim { get; set; } = new();

    /// <summary>Overlay look.</summary>
    public HudSettings Hud { get; set; } = new();

    /// <summary>Sonar overlay.</summary>
    public SonarSettings Sonar { get; set; } = new();

    /// <summary>Tactical map.</summary>
    public MapSettings Map { get; set; } = new();

    /// <summary>Free camera.</summary>
    public CameraSettings Camera { get; set; } = new();

    /// <summary>Spawn menu (F3).</summary>
    public SpawnSettings Spawn { get; set; } = new();

    /// <summary>Clamps every value into its valid range and replaces missing sections. Returns the fields it changed.</summary>
    public IReadOnlyList<string> Normalize()
    {
        var changed = new List<string>();
        General ??= Changed(new GeneralSettings(), nameof(General), changed);
        Aim ??= Changed(new AimSettings(), nameof(Aim), changed);
        Hud ??= Changed(new HudSettings(), nameof(Hud), changed);
        Sonar ??= Changed(new SonarSettings(), nameof(Sonar), changed);
        Map ??= Changed(new MapSettings(), nameof(Map), changed);
        Camera ??= Changed(new CameraSettings(), nameof(Camera), changed);
        Spawn ??= Changed(new SpawnSettings(), nameof(Spawn), changed);
        Spawn.Favorites = Spawn.Favorites is null ? Changed(new List<string>(), "Spawn.Favorites", changed)
            : Spawn.Favorites.Where(f => !string.IsNullOrWhiteSpace(f)).Distinct(StringComparer.Ordinal).ToList();
        Spawn.Quantity = (int)Clamp(Spawn.Quantity, 1, SpawnSettings.MaxQuantity, 1, "Spawn.Quantity", changed);

        Aim.WeaponZoom = Step(Aim.WeaponZoom, AimSettings.WeaponZoomSteps, 1f, "Aim.WeaponZoom", changed);
        Aim.HandZoom = Step(Aim.HandZoom, AimSettings.HandZoomSteps, AimSettings.DefaultHandZoom, "Aim.HandZoom", changed);
        Aim.Targets = Enum.IsDefined(Aim.Targets) ? Aim.Targets : Changed(TargetFilter.Hostile, "Aim.Targets", changed);
        Camera.Sight = Enum.IsDefined(Camera.Sight) ? Camera.Sight : Changed(SightMode.Normal, "Camera.Sight", changed);
        Hud.Scale = Clamp(Hud.Scale, 0.6f, 2f, 1f, "Hud.Scale", changed);
        Hud.Opacity = Clamp(Hud.Opacity, 0.2f, 1f, 1f, "Hud.Opacity", changed);
        Sonar.RangeMeters = Clamp(Sonar.RangeMeters, 100f, 2000f, 1000f, "Sonar.RangeMeters", changed);
        Map.RangeIndex = (int)Clamp(Map.RangeIndex, 0, MapSettings.RangesMeters.Length - 1, 1, "Map.RangeIndex", changed);
        Map.Corner = Enum.IsDefined(Map.Corner) ? Map.Corner : Changed(ScreenCorner.TopRight, "Map.Corner", changed);
        Camera.Speed = Clamp(Camera.Speed, 0.25f, 4f, 1f, "Camera.Speed", changed);
        foreach (KeyBinding binding in KeyBindings.All)
        {
            // Written back in the chord's own order ("ctrl + l" reads as "Ctrl+l"); unreadable or missing: the default.
            binding.Set(this, KeyChord.TryParse(binding.Get(this), out KeyChord chord) ? chord.ToString() : Changed(binding.Default, $"Keys.{binding.Id}", changed));
        }
        Schema = CurrentSchema;
        return changed;
    }

    private static T Changed<T>(T value, string field, List<string> changed)
    {
        changed.Add(field);
        return value;
    }

    /// <summary>The step of <paramref name="steps"/> nearest <paramref name="value"/> (a step that is gone reads as its neighbour).</summary>
    private static float Step(float value, float[] steps, float fallback, string field, List<string> changed)
    {
        if (!float.IsFinite(value))
        {
            return Changed(fallback, field, changed);
        }
        float nearest = steps.MinBy(step => MathF.Abs(step - value));
        if (nearest != value)
        {
            changed.Add(field);
        }
        return nearest;
    }

    private static float Clamp(float value, float min, float max, float fallback, string field, List<string> changed)
    {
        if (!float.IsFinite(value))
        {
            return Changed(fallback, field, changed);
        }
        float clamped = Math.Clamp(value, min, max);
        if (clamped != value)
        {
            changed.Add(field);
        }
        return clamped;
    }
}

/// <summary>Module switches and language.</summary>
public sealed class GeneralSettings
{
    /// <summary>Vision module: aim, sonar, maps, smart vision; its key (F4) opens the quick options. On by default.</summary>
    public bool Vision { get; set; } = true;

    /// <summary>
    /// The vision's key detaches the view (the free camera) instead of opening the quick options. Off by default: a
    /// player who never wants the free camera available leaves it off.
    /// </summary>
    public bool FreeCamera { get; set; }

    /// <summary>Spawn menu module (its key, F3 by default). Off by default.</summary>
    public bool Spawn { get; set; }
}

/// <summary>Prediction and the aimlock (it works only with smart vision on; the network delay and weak points always count).</summary>
public sealed class AimSettings
{
    /// <summary>Shows lead markers and the trajectory while operating a weapon.</summary>
    public bool Predict { get; set; } = true;

    /// <summary>
    /// The lock is on by itself whenever it can work (smart vision on, a weapon it guides in hand); its key then does
    /// nothing. Off by default: the key switches it on and off.
    /// </summary>
    public bool LockAlwaysOn { get; set; }

    /// <summary>Key or mouse button that toggles the lock (the game's <c>KeyOrMouse</c> text).</summary>
    public string LockBinding { get; set; } = "Mouse4";

    /// <summary>Draws the barrel's current trajectory.</summary>
    public bool ShowTrajectory { get; set; } = true;

    /// <summary>
    /// A plain handheld weapon's faint dashed line along the barrel without smart vision (with it, the infrared laser
    /// shows the line of fire). Off by default. Turrets and predicted weapons keep their own path either way.
    /// </summary>
    public bool HandLine { get; set; }

    /// <summary>Zoom-out factors offered while operating a turret (1 = the game's own limit).</summary>
    public static readonly float[] WeaponZoomSteps = [1f, 1.25f, 1.5f, 2f, 4f];

    /// <summary>How much farther the camera may zoom out while operating a turret, over the game's own (upgrades included).</summary>
    public float WeaponZoom { get; set; } = 1f;

    /// <summary>Factors offered for <see cref="HandZoom"/> (1 = the game's own).</summary>
    public static readonly float[] HandZoomSteps = [1f, 1.25f, 1.5f, 2f, 2.5f];

    /// <summary>The <see cref="HandZoom"/> a new profile starts with.</summary>
    public const float DefaultHandZoom = 1.5f;

    /// <summary>
    /// How much farther the view reaches while aiming a hand weapon: the game's aim offset for it (the weapon's own,
    /// scopes included, and whatever else raised it) times this.
    /// </summary>
    public float HandZoom { get; set; } = DefaultHandZoom;

    /// <summary>Who the aim marks, guides and follows.</summary>
    public TargetFilter Targets { get; set; } = TargetFilter.Hostile;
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

/// <summary>Overlay look.</summary>
public sealed class HudSettings
{
    /// <summary>Size of overlay marks relative to the game's UI scale.</summary>
    public float Scale { get; set; } = 1f;

    /// <summary>Opacity of overlay marks.</summary>
    public float Opacity { get; set; } = 1f;

    /// <summary>Edge arrows toward nearby threats outside the screen.</summary>
    public bool ThreatArrows { get; set; } = true;

    /// <summary>Short fading trails of the rounds in flight on the game's screen, in their shooter's colour.</summary>
    public bool Tracers { get; set; } = true;

    /// <summary>Warnings over armed grenades (time left, blast reach) and the predicted path of a throw being aimed.</summary>
    public bool Grenades { get; set; } = true;

    /// <summary>
    /// With smart vision on, marks the round's traitors, which only a server running Barohaka tells (its owner, or a
    /// player granted f3intel). Off by default: the client then neither asks nor marks.
    /// </summary>
    public bool Traitors { get; set; }

    /// <summary>Shows the timing overlay (diagnostics).</summary>
    public bool Diagnostics { get; set; }
}

/// <summary>Sonar overlay.</summary>
public sealed class SonarSettings
{
    /// <summary>Draws contacts, terrain and hazards over the sonar display.</summary>
    public bool Enhanced { get; set; } = true;

    /// <summary>Radius of the enhanced picture, metres.</summary>
    public float RangeMeters { get; set; } = 1000f;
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

/// <summary>Tactical map.</summary>
public sealed class MapSettings
{
    /// <summary>Radii the map cycles through, metres.</summary>
    public static readonly float[] RangesMeters = [15f, 40f, 120f, 400f];

    /// <summary>Open or closed.</summary>
    public bool Visible { get; set; }

    /// <summary>Index into <see cref="RangesMeters"/>.</summary>
    public int RangeIndex { get; set; } = 1;

    /// <summary>Where it sits.</summary>
    public ScreenCorner Corner { get; set; } = ScreenCorner.TopRight;

    /// <summary>Key that opens and closes the map.</summary>
    public string ToggleBinding { get; set; } = "M";

    /// <summary>Key that cycles the map's range.</summary>
    public string RangeBinding { get; set; } = "N";
}

/// <summary>Free camera.</summary>
public sealed class CameraSettings
{
    /// <summary>Pan speed multiplier.</summary>
    public float Speed { get; set; } = 1f;

    /// <summary>Speeds the free camera's menu steps through (the settings tab has a slider).</summary>
    public static readonly float[] SpeedSteps = [0.5f, 1f, 1.5f, 2f, 3f, 4f];

    /// <summary>How the world is seen, everywhere (<see cref="CycleBinding"/> cycles it).</summary>
    public SightMode Sight { get; set; } = SightMode.Normal;

    /// <summary>Key that turns smart vision on and off (F: free in the game's own bindings; B, its first wish, opens the chat box).</summary>
    public string SightBinding { get; set; } = "F";

    /// <summary>Key that cycles the sight modes.</summary>
    public string CycleBinding { get; set; } = "Ctrl+L";

    /// <summary>Key that opens the quick options, or turns the free camera on and off when <see cref="GeneralSettings.FreeCamera"/> is on.</summary>
    public string ToggleBinding { get; set; } = "F4";
}

/// <summary>How the world is seen.</summary>
public enum SightMode
{
    /// <summary>The game's own lighting.</summary>
    Normal,

    /// <summary>No darkness: the game's lighting off.</summary>
    FullLight,

    /// <summary>Amplified green light, the tube's grain and vignette, living beings glowing.</summary>
    NightVision,
}

/// <summary>Spawn menu (F3).</summary>
public sealed class SpawnSettings
{
    /// <summary>Most items one request may create.</summary>
    public const int MaxQuantity = 100;

    /// <summary>Favourite item identifiers.</summary>
    public List<string> Favorites { get; set; } = [];

    /// <summary>Last quantity used.</summary>
    public int Quantity { get; set; } = 1;

    /// <summary>Key that opens and closes the menu (F3: the console's own key, which Shift+F3 still opens).</summary>
    public string MenuBinding { get; set; } = "F3";
}
