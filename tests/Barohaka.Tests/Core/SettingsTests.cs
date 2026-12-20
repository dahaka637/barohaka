using System.Text.Json;
using Barohaka.Core.Settings;
using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class SettingsTests
{
    private static string Legacy => File.ReadAllText(Repo.Path("tests", "Barohaka.Tests", "Fixtures", "public-settings-2.0.1.json"));

    [Test]
    public static void Codec_ReadsTheLegacyPublicFile()
    {
        Check.Equal(SettingsCodec.ReadResult.Ok, SettingsCodec.Read(Legacy, out ModSettings read, out var normalized, out _));
        Check.Equal(0, normalized.Count, string.Join(", ", normalized));
        Check.Equal(TargetFilter.All, read.Aim.Targets);
        Check.Equal(1.5f, read.Aim.WeaponZoom);
        Check.Equal(0, read.Map.RangeIndex);
        Check.True(read.Map.Visible);
        Check.True(read.Hud.Doors);
        Check.False(read.Hud.ThreatArrows);
        Check.Equal("F", read.Camera.SightBinding);
        Check.Equal("F4", read.Camera.ToggleBinding);
    }

    [Test]
    public static void Codec_RoundTripKeepsWhatItDoesNotKnow()
    {
        SettingsCodec.Read(Legacy, out ModSettings read, out _, out _);
        read.Aim.Predict = false;
        using JsonDocument written = JsonDocument.Parse(SettingsCodec.Write(read));
        JsonElement root = written.RootElement;
        Check.Equal(1, root.GetProperty("Schema").GetInt32(), "the 2.0.x reads Schema 1");
        Check.False(root.GetProperty("Aim").GetProperty("Predict").GetBoolean());
        Check.Equal("NightVision", root.GetProperty("Camera").GetProperty("Sight").GetString());
        Check.Equal(1f, (float)root.GetProperty("Camera").GetProperty("Speed").GetDouble());
        Check.Equal("Ctrl+L", root.GetProperty("Camera").GetProperty("CycleBinding").GetString());
        Check.Equal("lever", root.GetProperty("Spawn").GetProperty("Favorites")[0].GetString());
        Check.True(root.GetProperty("General").GetProperty("Vision").GetBoolean());
        Check.False(root.GetProperty("Hud").GetProperty("Traitors").GetBoolean());
        Check.Equal(1000f, (float)root.GetProperty("Sonar").GetProperty("RangeMeters").GetDouble());
    }

    [Test]
    public static void Codec_AnUnknownEnumNameFallsBackToTheDefault()
    {
        Check.Equal(SettingsCodec.ReadResult.Ok, SettingsCodec.Read("""{"Aim":{"Targets":"Gone","Predict":false},"Map":{"Corner":"Middle"}}""",
            out ModSettings read, out var normalized, out _));
        Check.Equal(TargetFilter.Hostile, read.Aim.Targets);
        Check.Equal(ScreenCorner.TopRight, read.Map.Corner);
        Check.False(read.Aim.Predict, "the rest of the file is kept");
        Check.True(normalized.Contains("Aim.Targets") && normalized.Contains("Map.Corner"));
    }

    [Test]
    public static void Codec_GarbageIsUnreadable_NotAThrow()
    {
        foreach (string garbage in new[] { "", "{", "[1,2]", "null", "5" })
        {
            Check.Equal(SettingsCodec.ReadResult.Unreadable, SettingsCodec.Read(garbage, out ModSettings read, out _, out _), garbage);
            Check.True(read.Aim.Predict, "the defaults");
        }
    }

    [Test]
    public static void Codec_AMistypedValue_FallsBackAlone()
    {
        (string Json, string Field, Func<ModSettings, bool> Kept, Func<ModSettings, bool> Reset)[] cases =
        [
            ("""{"Hud":{"Scale":"big","Tracers":false}}""", "Hud.Scale", s => !s.Hud.Tracers, s => s.Hud.Scale == 1f),
            ("""{"Map":{"Corner":null,"RangeIndex":2}}""", "Map.Corner", s => s.Map.RangeIndex == 2, s => s.Map.Corner == ScreenCorner.TopRight),
            ("""{"Camera":{"SightBinding":5,"ToggleBinding":"F6"}}""", "Camera.SightBinding", s => s.Camera.ToggleBinding == "F6", s => s.Camera.SightBinding == "F"),
            ("""{"Aim":{"Targets":true,"Predict":false}}""", "Aim.Targets", s => !s.Aim.Predict, s => s.Aim.Targets == TargetFilter.Hostile),
            ("""{"Aim":5,"Hud":{"Tracers":false}}""", "Aim", s => !s.Hud.Tracers, s => s.Aim.Predict),
        ];
        foreach (var (json, field, kept, reset) in cases)
        {
            Check.Equal(SettingsCodec.ReadResult.Ok, SettingsCodec.Read(json, out ModSettings read, out var normalized, out string? error), $"{json}: {error}");
            Check.True(kept(read), $"{json}: the rest of the file is kept");
            Check.True(reset(read), $"{json}: the bad value is the default");
            Check.True(normalized.Contains(field), $"{json}: {string.Join(", ", normalized)}");
        }
    }

    [Test]
    public static void Codec_ClampsBadValues_AndFillsMissingSections()
    {
        var settings = new ModSettings();
        settings.Hud.Scale = 1.4f;
        settings.Map.Corner = ScreenCorner.BottomLeft;
        Check.Equal(SettingsCodec.ReadResult.Ok, SettingsCodec.Read(SettingsCodec.Write(settings), out var back, out var normalized, out _));
        Check.Near(1.4f, back.Hud.Scale, 1e-6f);
        Check.Equal(ScreenCorner.BottomLeft, back.Map.Corner);
        Check.Equal(0, normalized.Count);

        Check.Equal(SettingsCodec.ReadResult.Ok, SettingsCodec.Read("""{"Hud":{"Scale":99},"Aim":null}""", out var fixedUp, out normalized, out _));
        Check.Near(2f, fixedUp.Hud.Scale, 1e-6f);
        Check.True(fixedUp.Aim.Predict, "a null section becomes the defaults");
        Check.True(normalized.Contains("Hud.Scale"));
    }

    [Test]
    public static void Zoom_StepsToTheNearest()
    {
        SettingsCodec.Read("""{"Aim":{"WeaponZoom":8,"HandZoom":1.9}}""", out var read, out var normalized, out _);
        Check.Equal(4f, read.Aim.WeaponZoom, "8x is gone: the widest step left");
        Check.Equal(2f, read.Aim.HandZoom);
        Check.True(normalized.Contains("Aim.WeaponZoom"));
        Check.Equal(1.5f, new ModSettings().Aim.HandZoom, "1.5x by default");
    }

    [Test]
    public static void LockRadius_StepsToTheNearest_AndStartsAtTheLocksOwnDefault()
    {
        SettingsCodec.Read("""{"Aim":{"LockRadius":1000,"TurretLockRadius":70}}""", out var read, out var normalized, out _);
        Check.Equal(320f, read.Aim.LockRadius, "the widest step");
        Check.Equal(60f, read.Aim.TurretLockRadius, "each weapon kind its own");
        Check.True(normalized.Contains("Aim.LockRadius") && normalized.Contains("Aim.TurretLockRadius"));
        var fresh = new ModSettings().Aim;
        Check.Equal(Barohaka.Core.Targeting.AimAssist.DefaultCaptureRadius, fresh.LockRadius, "a new profile locks as before");
        Check.Equal(Barohaka.Core.Targeting.AimAssist.DefaultCaptureRadius, fresh.TurretLockRadius);
        Check.True(Array.IndexOf(AimSettings.LockRadiusSteps, fresh.LockRadius) >= 0, "the default is a step the slider shows");
    }

    [Test]
    public static void LaserMode_ReadsByName_AndAnUnknownOneIsBoth()
    {
        SettingsCodec.Read("""{"Aim":{"Laser":"Vision"}}""", out var read, out _, out _);
        Check.Equal(LaserMode.Vision, read.Aim.Laser);
        SettingsCodec.Read("""{"Aim":{"Laser":"Blinding"}}""", out var odd, out var normalized, out _);
        Check.Equal(LaserMode.Both, odd.Aim.Laser, "the default: with smart vision on or off");
        Check.True(normalized.Contains("Aim.Laser"));
        Check.Equal(LaserMode.Both, new ModSettings().Aim.Laser);
    }

    [Test]
    public static void TheLaser_Shows_AsItsModeSays()
    {
        Check.True(LaserMode.Both.Shows(smartVision: false));
        Check.True(LaserMode.Both.Shows(smartVision: true));
        Check.False(LaserMode.Vision.Shows(smartVision: false), "only through smart vision");
        Check.True(LaserMode.Vision.Shows(smartVision: true));
        Check.False(LaserMode.Off.Shows(smartVision: true));
    }

    [Test]
    public static void PredictionReach_ReadsByName_AndAnUnknownOneIsTheProjectile()
    {
        SettingsCodec.Read("""{"Aim":{"Reach":"Sight"}}""", out var read, out _, out _);
        Check.Equal(PredictionReach.Sight, read.Aim.Reach);
        SettingsCodec.Read("""{"Aim":{"Reach":"Telepathy"}}""", out var odd, out var normalized, out _);
        Check.Equal(PredictionReach.Projectile, odd.Aim.Reach, "as before: as far as the round reaches");
        Check.True(normalized.Contains("Aim.Reach"));
        Check.Equal(PredictionReach.Projectile, new ModSettings().Aim.Reach);
    }

    [Test]
    public static void Keys_KeepValidOnes_AndRepairOthers()
    {
        var settings = new ModSettings();
        foreach (KeyBinding binding in KeyBindings.All)
        {
            Check.Equal(binding.Default, binding.Get(settings), $"{binding.Id} starts at its default");
            Check.True(KeyChord.TryParse(binding.Default, out _), $"{binding.Id}'s default reads");
        }
        Check.Equal("menu|lock|map|range|sight", string.Join("|", KeyBindings.All.Select(b => b.Id)));
        settings.Camera.SightBinding = "shift+ctrl+K";
        settings.Map.ToggleBinding = "Ctrl+";
        settings.Aim.LockBinding = null!;
        IReadOnlyList<string> changed = settings.Normalize();
        Check.Equal("Ctrl+Shift+K", settings.Camera.SightBinding);
        Check.Equal("M", settings.Map.ToggleBinding, "an unreadable key goes back to the default");
        Check.Equal("Mouse4", settings.Aim.LockBinding);
        Check.True(changed.Contains("Keys.map") && changed.Contains("Keys.lock") && !changed.Contains("Keys.sight"));
    }

    [Test]
    public static void Store_WritesOnlyWhenChanged_AtMostEveryTwoSeconds()
    {
        string folder = Path.Combine(Path.GetTempPath(), "barohaka-settings-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(folder, "public-settings.json");
        Directory.CreateDirectory(folder);
        File.WriteAllText(path, Legacy);
        double now = 0;
        var store = new SettingsStore(path, () => now, _ => { });
        store.Load();
        DateTime written = File.GetLastWriteTimeUtc(path);
        store.FlushIfDue();
        Check.Equal(written, File.GetLastWriteTimeUtc(path), "nothing changed: nothing written");

        store.Update(s => s.Aim.Predict = false);
        store.FlushIfDue();
        Check.True(File.ReadAllText(path).Contains("\"Predict\": false"), "the first change goes out");
        now = 1;
        store.Update(s => s.Hud.Tracers = false);
        store.FlushIfDue();
        Check.True(File.ReadAllText(path).Contains("\"Tracers\": true"), "within two seconds it waits");
        now = 2.5;
        store.FlushIfDue();
        Check.True(File.ReadAllText(path).Contains("\"Tracers\": false"));
        Check.True(File.ReadAllText(path).Contains("NightVision"), "the 2.0.x's own keys stay");
    }

    [Test]
    public static void Store_AnUnreadableFileIsSetAside_NeverOverwritten()
    {
        string folder = Path.Combine(Path.GetTempPath(), "barohaka-settings-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(folder, "public-settings.json");
        Directory.CreateDirectory(folder);
        File.WriteAllText(path, "{ broken");
        var store = new SettingsStore(path, () => 0, _ => { });
        store.Load();
        Check.True(store.Current.Aim.Predict, "the defaults");
        Check.Equal(1, Directory.GetFiles(folder, "public-settings.json.unreadable-*").Length);
        Check.Equal("{ broken", File.ReadAllText(Directory.GetFiles(folder, "public-settings.json.unreadable-*")[0]));
    }

    [Test]
    public static void SonarRange_IsReadAsThe2xWroteIt_AndClamped()
    {
        SettingsCodec.Read("""{"Sonar":{"Enhanced":true,"RangeMeters":500}}""", out ModSettings kept, out _, out _);
        Check.Equal(500f, kept.Sonar.RangeMeters, "the 2.0.x's key, read again");
        SettingsCodec.Read("""{"Sonar":{"RangeMeters":99999}}""", out ModSettings clamped, out IReadOnlyList<string> normalized, out _);
        Check.Equal(2000f, clamped.Sonar.RangeMeters, "past 2000: clamped to it, as the 2.0.x did");
        Check.True(normalized.Contains("Sonar.RangeMeters"));
        Check.Equal(1000f, new ModSettings().Sonar.RangeMeters);
    }
}
