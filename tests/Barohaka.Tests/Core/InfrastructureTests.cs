using System.Numerics;
using Barohaka.Core.Localization;
using Barohaka.Core.Resilience;
using Barohaka.Core.Settings;
using Barohaka.Core.Targeting;
using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class InfrastructureTests
{
    [Test]
    public static void Breaker_OpensThenTripsForTheSession()
    {
        var breaker = new CircuitBreaker();
        double now = 0;
        for (int open = 1; open <= CircuitBreaker.OpensToTrip; open++)
        {
            for (int failure = 0; failure < CircuitBreaker.FailuresToOpen; failure++)
            {
                Check.True(breaker.Allows(now));
                breaker.RecordFailure(now, "boom");
            }
            Check.False(breaker.Allows(now));
            now += CircuitBreaker.CooldownSeconds + 0.1;
        }
        Check.Equal(BreakerState.Tripped, breaker.State);
        Check.False(breaker.Allows(now + 1000));
        breaker.Reset();
        Check.True(breaker.Allows(now));
    }

    [Test]
    public static void RateLimiter_CountsWhatItHolds()
    {
        var limiter = new RateLimiter(5);
        Check.True(limiter.TryPass(0, out _));
        Check.False(limiter.TryPass(1, out _));
        Check.False(limiter.TryPass(2, out _));
        Check.True(limiter.TryPass(6, out int suppressed));
        Check.Equal(2, suppressed);
    }

    [Test]
    public static void Settings_RoundTripAndClampBadValues()
    {
        var settings = new BarohakaSettings();
        settings.Hud.Scale = 1.4f;
        settings.Map.Corner = ScreenCorner.BottomLeft;
        Check.Equal(SettingsCodec.ReadResult.Ok, SettingsCodec.Read(SettingsCodec.Write(settings), out var back, out var normalized, out _));
        Check.Near(1.4f, back.Hud.Scale, 1e-6f);
        Check.Equal(ScreenCorner.BottomLeft, back.Map.Corner);
        Check.Equal(0, normalized.Count);

        Check.Equal(SettingsCodec.ReadResult.Ok, SettingsCodec.Read("""{"Hud":{"Scale":99},"Aim":null,"Unknown":1}""", out var fixedUp, out normalized, out _));
        Check.Near(2f, fixedUp.Hud.Scale, 1e-6f);
        Check.True(fixedUp.Aim.Predict, "a null section becomes the defaults");
        Check.True(normalized.Contains("Hud.Scale"));
    }

    [Test]
    public static void Settings_OldLightSwitchAndNewChoicesRead()
    {
        // 0.4.33 and earlier saved the free camera's light switch; it is gone, the file still reads.
        Check.Equal(SettingsCodec.ReadResult.Ok, SettingsCodec.Read("""{"Camera":{"FullBright":true,"Speed":2}}""", out var old, out _, out _));
        Check.Equal(SightMode.Normal, old.Camera.Sight);
        Check.Equal(2f, old.Camera.Speed);
        Check.Equal(SettingsCodec.ReadResult.Ok, SettingsCodec.Read("""{"Camera":{"Sight":"NightVision"},"Aim":{"Targets":"All"}}""", out var chosen, out _, out _));
        Check.Equal(SightMode.NightVision, chosen.Camera.Sight);
        Check.Equal(TargetFilter.All, chosen.Aim.Targets);
    }

    [Test]
    public static void Settings_OptionsThatAreGoneStillRead()
    {
        // 1.1.0 had an aimlock switch, latency and weak point switches, a language and an 8x aiming zoom (docs/adr/0015).
        string old = """{"General":{"Language":"ru","RequireVisor":false},"Aim":{"Lock":false,"LatencyCompensation":false,"WeakPoints":false,"WeaponZoom":8,"Predict":false}}""";
        Check.Equal(SettingsCodec.ReadResult.Ok, SettingsCodec.Read(old, out var read, out var normalized, out _));
        Check.False(read.Aim.Predict, "what is still an option keeps its value");
        Check.Equal(4f, read.Aim.WeaponZoom, "8x is gone: the widest step left");
        Check.True(normalized.Contains("Aim.WeaponZoom"));
        Check.Equal(SettingsCodec.ReadResult.Ok, SettingsCodec.Read("""{"Aim":{"WeaponZoom":1.3}}""", out var between, out _, out _));
        Check.Equal(1.25f, between.Aim.WeaponZoom, "a value between steps reads as the nearest");
        Check.Equal(SettingsCodec.ReadResult.Ok, SettingsCodec.Read("""{"Aim":{"HandZoom":3}}""", out var hand, out _, out _));
        Check.Equal(2.5f, hand.Aim.HandZoom, "the hand weapon's reach goes up to 2.5x");
        Check.Equal(SettingsCodec.ReadResult.Ok, SettingsCodec.Read("""{"Aim":{"HandZoom":1.9}}""", out var nearHand, out _, out _));
        Check.Equal(2f, nearHand.Aim.HandZoom, "the nearest step");
        Check.Equal(1.5f, new BarohakaSettings().Aim.HandZoom, "1.5x by default");
        Check.Equal(SettingsCodec.ReadResult.Ok, SettingsCodec.Read("""{"Aim":{}}""", out var unset, out _, out _));
        Check.Equal(1.5f, unset.Aim.HandZoom, "a profile that never set it starts at 1.5x");
    }

    [Test]
    public static void PublicProfile_HoldsWhatAPublicPlayerHasNoOptionFor()
    {
        var settings = new BarohakaSettings();
        settings.General.Vision = false;
        settings.General.FreeCamera = settings.General.Spawn = settings.Hud.Traitors = settings.Hud.Diagnostics = true;
        settings.Camera.Sight = SightMode.FullLight;
        settings.Aim.Predict = false;
        Check.True(PublicProfile.Apply(settings));
        Check.True(settings.General.Vision);
        Check.False(settings.General.FreeCamera || settings.General.Spawn || settings.Hud.Traitors || settings.Hud.Diagnostics);
        Check.Equal(SightMode.Normal, settings.Camera.Sight);
        Check.False(settings.Aim.Predict, "an option the public player has is left alone");
        Check.False(PublicProfile.Apply(settings), "nothing left to change");
        settings.Camera.Sight = SightMode.NightVision;
        Check.False(PublicProfile.Apply(settings), "smart vision is a public mode");
    }

    [Test]
    public static void ModSettingsPage_TouchesOnlyItsKeysSizeAndOpacity()
    {
        var page = new BarohakaSettings();
        page.Camera.ToggleBinding = "F6";
        page.Hud.Scale = 1.5f;
        page.Hud.Opacity = 0.4f;
        page.Aim.Predict = false; // an F4 option: not the page's
        var current = new BarohakaSettings();
        Check.True(ModSettingsPage.Differs(page, current, KeyBindings.Public));

        ModSettingsPage.Take(page, current, KeyBindings.Public);
        Check.Equal("F6", current.Camera.ToggleBinding);
        Check.Equal(1.5f, current.Hud.Scale);
        Check.Equal(0.4f, current.Hud.Opacity);
        Check.True(current.Aim.Predict, "what the page does not show is left alone");
        Check.False(ModSettingsPage.Differs(page, current, KeyBindings.Public));

        page.Spawn.MenuBinding = "F7"; // not a public key
        Check.False(ModSettingsPage.Differs(page, current, KeyBindings.Public), "a key the edition does not read is not on its page");
    }

    [Test]
    public static void Keys_ThePublicEditionHasNoCycleNorSpawnKey()
    {
        Check.Equal("menu|lock|map|range|sight", string.Join("|", KeyBindings.Public.Select(b => b.Id)));
        Check.True(KeyBindings.Public.All(KeyBindings.All.Contains));
    }

    [Test]
    public static void Settings_UnreadableFileGivesDefaults()
    {
        Check.Equal(SettingsCodec.ReadResult.Unreadable, SettingsCodec.Read("{ not json", out var settings, out _, out string? error));
        Check.True(settings.General.Vision);
        Check.True(error is not null);
    }

    [Test]
    public static void Localizer_FallsBackToEnglishThenToTheKey()
    {
        var localizer = new Localizer();
        Check.True(localizer.TryLoad("en", """{"a":"A","b":"B"}""", out _));
        Check.True(localizer.TryLoad("pt-BR", """{"a":"Á"}""", out _));
        localizer.Select("pt-BR");
        Check.Equal("Á", localizer.Get("a"));
        Check.Equal("B", localizer.Get("b"));
        Check.Equal("c", localizer.Get("c"));
        localizer.Select("xx");
        Check.Equal("en", localizer.Language);
    }

    [Test]
    public static void ShippedTranslations_AreValidAndComplete()
    {
        var localizer = new Localizer();
        string[] files = Directory.GetFiles(Repo.Path("content", "lang"), "*.json");
        Check.True(files.Any(f => Path.GetFileNameWithoutExtension(f) == "en"));
        foreach (string file in files)
        {
            Check.True(localizer.TryLoad(Path.GetFileNameWithoutExtension(file), File.ReadAllText(file), out string? error), error);
        }
        localizer.Select("en");
        foreach (string language in localizer.Languages)
        {
            string[] missing = localizer.MissingKeys(language).ToArray();
            Check.Equal(0, missing.Length, $"{language} lacks {string.Join(", ", missing)}");
        }
        // Every translation keeps the English placeholders, or string.Format would throw or drop a value.
        var english = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Repo.Path("content", "lang", "en.json")))!;
        foreach (string file in files)
        {
            var texts = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))!;
            foreach (var (key, text) in texts)
            {
                Check.Equal(Placeholders(english[key]), Placeholders(text), $"{Path.GetFileName(file)} {key}");
            }
        }

        static string Placeholders(string text) => string.Join(",", System.Text.RegularExpressions.Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).Order());
    }

    [Test]
    public static void MotionEstimator_SmoothsAndRejectsTeleports()
    {
        var estimator = new MotionEstimator();
        for (int i = 0; i <= 120; i++)
        {
            estimator.Observe(new Vector2(2f * i / 60f, 0f), i / 60.0);
        }
        Check.Near(new Vector2(2f, 0f), estimator.Acceleration, 0.05f, "constant acceleration is found");
        estimator.Observe(new Vector2(500f, 0f), 121 / 60.0);
        Check.AtMost(MotionEstimator.MaxAcceleration, estimator.Acceleration.Length());
    }
}
