using System.Text.Json;
using System.Text.Json.Serialization;

namespace Barohaka.Core.Settings;

/// <summary>
/// Everything the player can change, persisted as JSON in ModData/Barohaka/public-settings.json. The file is the 2.0.x's
/// (Schema 1, the same property names), and keys this version does not know are kept and written back
/// (<see cref="Extra"/>), so the 2.0.x still reads it. Missing or invalid values fall back to these defaults (<see cref="Normalize"/>).
/// </summary>
public sealed class ModSettings
{
    /// <summary>Schema written: the 2.0.x's, which this one extends without breaking.</summary>
    public const int CurrentSchema = 1;

    /// <summary>Schema of the file this came from.</summary>
    public int Schema { get; set; } = CurrentSchema;

    /// <summary>Prediction and lock.</summary>
    public AimSettings Aim { get; set; } = new();

    /// <summary>Overlay look and marks.</summary>
    public HudSettings Hud { get; set; } = new();

    /// <summary>Sonar overlay.</summary>
    public SonarSettings Sonar { get; set; } = new();

    /// <summary>Tactical map.</summary>
    public MapSettings Map { get; set; } = new();

    /// <summary>The keys the 2.0.x kept under its free camera's section (quick options, smart vision).</summary>
    public CameraSettings Camera { get; set; } = new();

    /// <summary>Keys this version does not read (the special edition's, older versions'), written back as they were.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }

    /// <summary>Clamps every value into its valid range and replaces missing sections. Returns the fields it changed.</summary>
    public IReadOnlyList<string> Normalize()
    {
        var changed = new List<string>();
        Aim ??= Changed(new AimSettings(), nameof(Aim), changed);
        Hud ??= Changed(new HudSettings(), nameof(Hud), changed);
        Sonar ??= Changed(new SonarSettings(), nameof(Sonar), changed);
        Map ??= Changed(new MapSettings(), nameof(Map), changed);
        Camera ??= Changed(new CameraSettings(), nameof(Camera), changed);

        Aim.WeaponZoom = Step(Aim.WeaponZoom, AimSettings.WeaponZoomSteps, 1f, "Aim.WeaponZoom", changed);
        Aim.HandZoom = Step(Aim.HandZoom, AimSettings.HandZoomSteps, AimSettings.DefaultHandZoom, "Aim.HandZoom", changed);
        Aim.LockRadius = Step(Aim.LockRadius, AimSettings.LockRadiusSteps, AimSettings.DefaultLockRadius, "Aim.LockRadius", changed);
        Aim.TurretLockRadius = Step(Aim.TurretLockRadius, AimSettings.LockRadiusSteps, AimSettings.DefaultLockRadius, "Aim.TurretLockRadius", changed);
        Aim.Reach = Enum.IsDefined(Aim.Reach) ? Aim.Reach : Changed(PredictionReach.Projectile, "Aim.Reach", changed);
        Aim.Laser = Enum.IsDefined(Aim.Laser) ? Aim.Laser : Changed(LaserMode.Both, "Aim.Laser", changed);
        Aim.Targets = Enum.IsDefined(Aim.Targets) ? Aim.Targets : Changed(TargetFilter.Hostile, "Aim.Targets", changed);
        Hud.Scale = Clamp(Hud.Scale, HudSettings.MinScale, HudSettings.MaxScale, 1f, "Hud.Scale", changed);
        Hud.Opacity = Clamp(Hud.Opacity, HudSettings.MinOpacity, 1f, 1f, "Hud.Opacity", changed);
        Sonar.RangeMeters = Clamp(Sonar.RangeMeters, 100f, 2000f, 1000f, "Sonar.RangeMeters", changed);
        Map.RangeIndex = (int)Clamp(Map.RangeIndex, 0, MapSettings.RangesMeters.Length - 1, 1, "Map.RangeIndex", changed);
        Map.Corner = Enum.IsDefined(Map.Corner) ? Map.Corner : Changed(ScreenCorner.TopRight, "Map.Corner", changed);
        foreach (KeyBinding binding in KeyBindings.All)
        {
            // Written back in the chord's own order ("ctrl + l" reads as "Ctrl+l"); unreadable or missing: the default.
            string? text = binding.Get(this);
            binding.Set(this, text is not null && KeyChord.TryParse(text, out KeyChord chord) ? chord.ToString()
                : Changed(binding.Default, $"Keys.{binding.Id}", changed));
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
