using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Ballistics;

/// <summary>The angles a launcher can point to: a centre and a half width, radians. A full circle has no limits.</summary>
public readonly record struct AngleArc(float Center, float HalfWidth)
{
    /// <summary>An arc with no limits.</summary>
    public static AngleArc Full => new(0f, MathF.PI);

    /// <summary>True when the arc covers every direction.</summary>
    public bool IsFull => HalfWidth >= MathF.PI - 1e-5f;

    /// <summary>True when <paramref name="angle"/> is inside the arc.</summary>
    public bool Contains(float angle) => IsFull || MathF.Abs(Angle.Delta(Center, angle)) <= HalfWidth + 1e-5f;

    /// <summary>The angle inside the arc closest to <paramref name="angle"/>.</summary>
    public float Clamp(float angle)
    {
        if (Contains(angle))
        {
            return angle;
        }
        float delta = Angle.Delta(Center, angle);
        return Angle.Wrap(Center + MathF.CopySign(HalfWidth, delta));
    }
}
