using Barohaka.Core.Settings;
using Barohaka.Localization;
using Barohaka.Rendering;
using Barohaka.Runtime;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Interface;

/// <summary>
/// Timing overlay (Settings: Hud.Diagnostics, or "barohaka" in the console for a text report): mean, 95th percentile and
/// worst milliseconds per module over the last four seconds. Refreshed twice a second so it costs nothing measurable.
/// </summary>
internal sealed class DiagnosticsModule(ModuleHost host) : Module, IDrawsHud
{
    private const double RefreshSeconds = 0.5;
    private readonly List<(string Text, Vector2 Size)> lines = [];
    private double nextRefresh;

    public override string Name => "diagnostics";

    public override bool IsWanted(BarohakaSettings settings) => settings.Hud.Diagnostics;

    public void DrawHud(SpriteBatch spriteBatch, Camera cam)
    {
        double now = Timing.TotalTime;
        if (now >= nextRefresh)
        {
            nextRefresh = now + RefreshSeconds;
            lines.Clear();
            Add(Texts.Get("diag.title"));
            foreach (Module module in host.Modules)
            {
                if (module.Stats is null || module == this)
                {
                    continue;
                }
                var (mean, p95, max) = module.Stats.Summarize();
                Add(module.Enabled
                    ? $"{module.Name,-12} {mean,6:0.000} {p95,6:0.000} {max,6:0.000}"
                    : $"{module.Name,-12} —");
            }
        }
        float s = Draw.Scale;
        // Left edge, under the game's crew buttons: the right side belongs to the map.
        Vector2 position = new(14f * s, 96f * s);
        foreach (var (text, size) in lines)
        {
            Draw.Text(spriteBatch, GUIStyle.MonospacedFont, text, position, Theme.Ink * 0.85f, Vector2.Zero, size);
            position.Y += size.Y + 2f * s;
        }
    }

    private void Add(string text) => lines.Add((text, GUIStyle.MonospacedFont.MeasureString(text)));
}
