namespace Barohaka.Core.Layout;

/// <summary>
/// How far the sonar display is widened past the instrument's own range (1: not at all): with its zoom slider at the
/// widest, the wheel keeps zooming out up to the settings' radius; zooming in from a widened view narrows it first. The
/// shown widening eases to the wanted one.
/// </summary>
public sealed class SonarWidening
{
    /// <summary>Widening per wheel notch.</summary>
    public const float Step = 1.3f;

    /// <summary>The widening wanted.</summary>
    public float Target { get; private set; } = 1f;

    /// <summary>The widening shown, eased toward <see cref="Target"/>.</summary>
    public float Shown { get; private set; } = 1f;

    /// <summary>True while the display is shown wider than the instrument.</summary>
    public bool Widened => Shown > 1.001f;

    /// <summary>
    /// A wheel turn of <paramref name="notches"/> (negative: out) over the display; true when the game moved its zoom
    /// slider in with it and the slider should go back to its widest (the view narrows instead).
    /// </summary>
    public bool Wheel(float notches, bool atWidestZoom, float most)
    {
        bool reset = false;
        if (notches < 0f && atWidestZoom)
        {
            Target *= MathF.Pow(Step, -notches);
        }
        else if (notches > 0f && Target > 1f)
        {
            Target /= MathF.Pow(Step, notches);
            reset = true;
        }
        Target = Math.Clamp(Target, 1f, MathF.Max(1f, most));
        return reset;
    }

    /// <summary>One tick of easing; <paramref name="most"/> may have shrunk (another sonar, a setting).</summary>
    public void Ease(float deltaTime, float most)
    {
        Target = Math.Clamp(Target, 1f, MathF.Max(1f, most));
        Shown += (Target - Shown) * MathF.Min(1f, deltaTime * 12f);
        if (MathF.Abs(Shown - Target) < 0.002f)
        {
            Shown = Target;
        }
    }

    /// <summary>Another display, or none: the instrument's own range.</summary>
    public void Restart() => Target = Shown = 1f;
}
