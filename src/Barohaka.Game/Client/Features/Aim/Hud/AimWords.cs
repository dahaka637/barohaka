using Barohaka.Client.Platform;
using Barohaka.Core.Aim;
using Barohaka.Core.Ballistics;
using Barohaka.Core.World;
using Barotrauma;

namespace Barohaka.Client.Features.Aim.Hud;

/// <summary>
/// The aim HUD's words in the game's language, read once per language (a frame allocates none): the lock's states and
/// events, the units, the reasons a shot does not reach (<see cref="AimText"/>), the readiness and the structure names.
/// </summary>
internal sealed class AimWords(Texts texts)
{
    private readonly string?[] blockedBy = new string?[Enum.GetValues<StructureKind>().Length];
    private LanguageIdentifier language;

    public string Following = "", NoShot = "", Nothing = "", Lost = "", Released = "", On = "", Off = "", NeedsVision = "";
    public string Metres = "{0} m", Seconds = "{0} s", Danger = "", Reloading = "", ReloadingSeconds = "{0} s", NoAmmo = "", NoPower = "";
    public string OwnHull = "", Blocked = "";

    /// <summary>Reads them again when the game's language changed.</summary>
    public void Refresh()
    {
        LanguageIdentifier current = GameSettings.CurrentConfig.Language;
        if (current == language && Following.Length > 0)
        {
            return;
        }
        language = current;
        Following = texts.Get("aim.lock.tracking");
        NoShot = texts.Get("aim.lock.holding");
        Nothing = texts.Get("aim.lock.nothing");
        Lost = texts.Get("aim.lock.lost");
        Released = texts.Get("aim.lock.released");
        On = texts.Get("aim.lockstate.on");
        Off = texts.Get("aim.lockstate.off");
        NeedsVision = texts.Get("aim.lockstate.vision");
        Metres = texts.Get("unit.meters");
        Seconds = texts.Get("unit.seconds");
        Danger = texts.Get("aim.danger");
        Reloading = texts.Get("aim.reloading");
        ReloadingSeconds = texts.Get("aim.reloading.seconds");
        NoAmmo = texts.Get("aim.noammo");
        NoPower = texts.Get("aim.nopower");
        OwnHull = texts.Get("aim.status.ownHull");
        Blocked = texts.Get("aim.status.blocked");
        Array.Clear(blockedBy);
    }

    /// <summary>Why a shot does not reach: what blocks it (the structure named), else why no solution; null for a clear hit.</summary>
    public string? Reason(bool blocked, StructureKind? by, bool heldWeapon, AimStatus status)
    {
        if (!blocked)
        {
            return AimText.Status(status) is { } key ? texts.Get(key) : null;
        }
        var (reason, structure) = AimText.Blocked(by, heldWeapon);
        if (structure is null || by is not { } kind)
        {
            return reason == "aim.status.ownHull" ? OwnHull : Blocked;
        }
        return blockedBy[(int)kind] ??= texts.Format(reason, texts.Get(structure));
    }

    /// <summary>The readiness's word and the tenths to put in it (-1 none); null when ready.</summary>
    public (string? Word, int Tenths) Readiness(WeaponReadiness readiness, float seconds)
    {
        var (key, tenths) = AimText.Readiness(readiness, seconds);
        return key switch
        {
            null => (null, -1),
            "aim.reloading.seconds" => (ReloadingSeconds, tenths),
            "aim.reloading" => (Reloading, -1),
            "aim.noammo" => (NoAmmo, -1),
            _ => (NoPower, -1),
        };
    }
}
