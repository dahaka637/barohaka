using Barohaka.Client.Platform;
using Barohaka.Client.World;
using Barohaka.Client.World.Hazards;
using Barohaka.Core.World;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Vision.Hud;

/// <summary>
/// Smart vision's visor on the HUD: closed doors (an option), the beings' outlines, hazards, points of interest, hostile
/// marks, the eyepiece's vignette, then its panel and alert above it. Every text through the layout.
/// </summary>
internal sealed class VisionHud
{
    private readonly ClientContext context;
    private readonly VisionWords words;
    private readonly HazardTags hazards;
    private readonly PointMarks points = new();
    private readonly HostileMarks hostiles;
    private readonly VisorPanel panel;

    public VisionHud(ClientContext context)
    {
        this.context = context;
        words = new VisionWords(context.Texts);
        hazards = new HazardTags(words);
        hostiles = new HostileMarks(words, context);
        panel = new VisorPanel(words);
    }

    /// <summary>The harmful zone the player stands in, if any (the alert).</summary>
    public HazardKind? Inside { get; set; }

    public void Plan(HudFrame hud, Beings beings, PointReader pointReader)
    {
        words.Refresh();
        IReadOnlyList<HazardZone> zones = context.Hazards.Zones;
        panel.Plan(hud, beings.HostilesInView, Inside);
        hostiles.Plan(hud, beings);
        hazards.Plan(hud, zones);
        points.Plan(hud, pointReader.Points);
    }

    public void Draw(SpriteBatch sb, HudFrame hud, Beings beings, PointReader pointReader, Outlines outlines, Tube tube, float exposure)
    {
        if (context.Settings.Hud.Doors)
        {
            ClosedDoors.Draw(sb, hud);
        }
        outlines.Compose(sb);
        hazards.Draw(sb, hud, context.Hazards.Zones);
        points.Draw(sb, hud, pointReader.Points);
        hostiles.Draw(sb, hud, beings);
        tube.Vignette(sb, hud.Screen);
        panel.Draw(sb, hud, beings.HostilesInView, exposure, Inside);
    }
}
