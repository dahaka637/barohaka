using Barohaka.Client.Platform;
using Barohaka.Core.World;
using Barotrauma;

namespace Barohaka.Client.Features.Vision.Hud;

/// <summary>The visor's words in the game's language, read once per language: the panel, the light meter, each zone's tag and alert.</summary>
internal sealed class VisionWords(Texts texts)
{
    private readonly string[] tags = new string[Enum.GetValues<HazardKind>().Length];
    private readonly string[] alerts = new string[Enum.GetValues<HazardKind>().Length];
    private LanguageIdentifier language;

    public string Title = "", Hostiles = "{0}", Metres = "{0} m", Light = "", Shadow = "", Dim = "", Lit = "";

    public void Refresh()
    {
        LanguageIdentifier current = GameSettings.CurrentConfig.Language;
        if (current == language && Title.Length > 0)
        {
            return;
        }
        language = current;
        Title = texts.Get("vision.title");
        Hostiles = texts.Get("vision.hostiles");
        Metres = texts.Get("unit.meters");
        Light = texts.Get("vision.light");
        Shadow = texts.Get("vision.light.shadow");
        Dim = texts.Get("vision.light.dim");
        Lit = texts.Get("vision.light.lit");
        foreach (HazardKind kind in Enum.GetValues<HazardKind>())
        {
            tags[(int)kind] = texts.Get(Key(kind)).ToUpperInvariant();
            alerts[(int)kind] = texts.Format("vision.inside", tags[(int)kind]);
        }
    }

    public string Tag(HazardKind kind) => tags[(int)kind];

    public string Alert(HazardKind kind) => alerts[(int)kind];

    private static string Key(HazardKind kind) => kind switch
    {
        HazardKind.Vent => "hazard.vent",
        HazardKind.Spores => "hazard.spores",
        HazardKind.Web => "hazard.web",
        HazardKind.Gas => "hazard.gas",
        HazardKind.Current => "hazard.current",
        _ => "hazard.damage",
    };
}
