using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Presentation;

/// <summary>The blends smart vision's passes combine images with (docs/04); each one written as the sum it computes.</summary>
internal static class ThemeBlends
{
    /// <summary>How much of the frame's colour the tube takes away: a trace is kept, so a red alarm still reads as such.</summary>
    public const float Desaturation = 0.85f;

    /// <summary>dst · (1 + src): every pixel brighter by the source's share.</summary>
    public static readonly BlendState Gain = new()
    {
        ColorSourceBlend = Blend.DestinationColor, ColorDestinationBlend = Blend.One, ColorBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Add,
    };

    /// <summary>src · k + dst · (1 − k): the frame's brightness laid over the frame itself.</summary>
    public static readonly BlendState Mix = new()
    {
        ColorSourceBlend = Blend.BlendFactor, ColorDestinationBlend = Blend.InverseBlendFactor, ColorBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Add,
        BlendFactor = new Color(Desaturation, Desaturation, Desaturation, Desaturation),
    };

    /// <summary>dst · src: the tone.</summary>
    public static readonly BlendState Multiply = new()
    {
        ColorSourceBlend = Blend.DestinationColor, ColorDestinationBlend = Blend.Zero, ColorBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Add,
    };

    /// <summary>dst + src, for premultiplied images (the silhouettes and their edge).</summary>
    public static readonly BlendState Add = new()
    {
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One, ColorBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Add,
    };

    /// <summary>max(dst, src): the silhouettes spread without adding up (adding would wash their colour out to white).</summary>
    public static readonly BlendState Max = new()
    {
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One, ColorBlendFunction = BlendFunction.Max,
        AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Max,
    };

    /// <summary>dst · (1 − src alpha): the silhouette erased from its spread copy, leaving its edge.</summary>
    public static readonly BlendState Erase = new()
    {
        ColorSourceBlend = Blend.Zero, ColorDestinationBlend = Blend.InverseSourceAlpha, ColorBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.InverseSourceAlpha, AlphaBlendFunction = BlendFunction.Add,
    };

    /// <summary>dst − src: the vision's own ambient taken out of the light map, leaving the light lamps add.</summary>
    public static readonly BlendState Less = new()
    {
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One, ColorBlendFunction = BlendFunction.ReverseSubtract,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Add,
    };

    /// <summary>src · (1 − dst): with white, one minus the image (where it is lit becomes where the noise stays).</summary>
    public static readonly BlendState Invert = new()
    {
        ColorSourceBlend = Blend.InverseDestinationColor, ColorDestinationBlend = Blend.Zero, ColorBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Add,
    };

    /// <summary>dst + src · (1 − dst): light added the less the brighter the picture already is (a screen blend).</summary>
    public static readonly BlendState Screen = new()
    {
        ColorSourceBlend = Blend.InverseDestinationColor, ColorDestinationBlend = Blend.One, ColorBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Add,
    };

    /// <summary>A grey of <paramref name="value"/> on every channel, alpha included when <paramref name="alpha"/> is null (added light scales all four).</summary>
    public static Color Grey(float value, float? alpha = 1f) => new(value, value, value, alpha ?? value);

    /// <summary>The brighter of two colours on each channel, opaque.</summary>
    public static Color Brightest(Color a, Color b) => new(Math.Max(a.R, b.R), Math.Max(a.G, b.G), Math.Max(a.B, b.B));

    /// <summary>The eight directions an image is spread in, one pixel each.</summary>
    public static readonly Point[] Spread = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(-1, 1), new(1, -1), new(-1, -1)];
}
