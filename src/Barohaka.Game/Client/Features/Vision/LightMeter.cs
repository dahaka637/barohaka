using Barotrauma;
using Barotrauma.Lights;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.Features.Vision;

/// <summary>
/// How much lamp light reaches the player, 0 (dark) to 1 (fully lit), four times a second, eased for the panel and the
/// tube's noise: every lamp within its range adds its brightness (colour, alpha, flicker) fading to its edge, unless a
/// wall stands between (rock and hulls alike); outside, a lamp inside a hull does not count. Lamps are not aimed here: a
/// spotlight counts all round (an estimate that errs toward caution).
/// </summary>
internal sealed class LightMeter
{
    private const double Interval = 0.25;

    private double measuredAt = double.NegativeInfinity;
    private float measured;

    /// <summary>The eased exposure.</summary>
    public float Shown { get; private set; }

    public void Update(Character me, double now, float deltaTime)
    {
        if (now - measuredAt >= Interval)
        {
            measuredAt = now;
            measured = Measure(me);
        }
        Shown += (measured - Shown) * MathF.Min(1f, deltaTime * 6f);
    }

    private static float Measure(Character me)
    {
        Vector2 at = me.WorldPosition;
        float sum = 0f;
        foreach (LightSource light in GameMain.LightManager.Lights)
        {
            if (!light.Enabled || light.IsBackground || light.Range < 1f || light.CurrentBrightness <= 0.01f)
            {
                continue;
            }
            Vector2 lamp = light.WorldPosition;
            float distance = Vector2.Distance(lamp, at);
            if (distance >= light.Range)
            {
                continue;
            }
            Color color = light.Color;
            float value = (1f - distance / light.Range) * (0.3f * color.R + 0.59f * color.G + 0.11f * color.B) / 255f * (color.A / 255f) * light.CurrentBrightness;
            // Outside, a lamp inside a hull does not light the water; walls between: cast from the player along the world
            // offset, in the player's own physics space (as the game's own sight test does).
            if (value < 0.02f || me.Submarine is null && light.ParentSub is not null && Hull.FindHull(lamp) is not null
                || Submarine.CheckVisibility(me.SimPosition, me.SimPosition + (lamp - at) / 100f) is not null)
            {
                continue;
            }
            sum += value;
            if (sum >= 1f)
            {
                return 1f;
            }
        }
        return sum;
    }
}
