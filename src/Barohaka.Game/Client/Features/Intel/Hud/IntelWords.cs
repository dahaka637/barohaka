using Barohaka.Client.Platform;
using Barohaka.Client.World.Intel;
using Barotrauma;

namespace Barohaka.Client.Features.Intel.Hud;

/// <summary>The intelligence's words in the game's language, read once per language.</summary>
internal sealed class IntelWords(Texts texts)
{
    private readonly string[] kinds = new string[Enum.GetValues<TargetKind>().Length];
    private LanguageIdentifier language;

    public string Seconds = "{0} s", Armed = "", Empty = "", Rebel = "", Floor = "", Metres = "{0} m";

    /// <summary>Reads them again when the game's language changed; true then (the words built from them go too).</summary>
    public bool Refresh()
    {
        LanguageIdentifier current = GameSettings.CurrentConfig.Language;
        if (current == language && Armed.Length > 0)
        {
            return false;
        }
        language = current;
        Seconds = texts.Get("intel.bomb.seconds");
        Armed = texts.Get("intel.bomb");
        Empty = texts.Get("intel.bomb.empty");
        Rebel = texts.Get("intel.rebel");
        Floor = texts.Get("intel.where.floor");
        Metres = texts.Get("unit.meters");
        kinds[(int)TargetKind.Fetch] = texts.Get("intel.kind.fetch");
        kinds[(int)TargetKind.Collect] = texts.Get("intel.kind.collect");
        kinds[(int)TargetKind.Destroy] = texts.Get("intel.kind.destroy");
        kinds[(int)TargetKind.Kill] = texts.Get("intel.kind.kill");
        kinds[(int)TargetKind.Rescue] = texts.Get("intel.kind.rescue");
        kinds[(int)TargetKind.Scan] = texts.Get("intel.kind.scan");
        kinds[(int)TargetKind.Fix] = texts.Get("intel.kind.fix");
        return true;
    }

    public string Kind(TargetKind kind) => kinds[(int)kind];
}
