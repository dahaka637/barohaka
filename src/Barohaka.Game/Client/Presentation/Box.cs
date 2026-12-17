using Microsoft.Xna.Framework;

namespace Barohaka.Client.Presentation;

/// <summary>A rectangle on screen, pixels.</summary>
internal readonly record struct Box(float X, float Y, float W, float H)
{
    public Vector2 Min => new(X, Y);

    public Vector2 Max => new(X + W, Y + H);

    public float Right => X + W;

    public float Bottom => Y + H;

    public Vector2 Center => new(X + W / 2f, Y + H / 2f);

    public bool Contains(Vector2 point) => point.X >= X && point.X < X + W && point.Y >= Y && point.Y < Y + H;

    public Box Inset(float d) => new(X + d, Y + d, MathF.Max(W - 2f * d, 0f), MathF.Max(H - 2f * d, 0f));

    public Box Inset(float horizontal, float vertical) => new(X + horizontal, Y + vertical, MathF.Max(W - 2f * horizontal, 0f), MathF.Max(H - 2f * vertical, 0f));

    /// <summary>The strip of <paramref name="height"/> at the top, and what is left under it after <paramref name="gap"/>.</summary>
    public (Box Top, Box Remaining) SplitTop(float height, float gap = 0f) =>
        (new Box(X, Y, W, height), new Box(X, Y + height + gap, W, MathF.Max(H - height - gap, 0f)));

    /// <summary>The strip of <paramref name="height"/> at the bottom, and what is left above it after <paramref name="gap"/>.</summary>
    public (Box Bottom, Box Remaining) SplitBottom(float height, float gap = 0f) =>
        (new Box(X, Y + H - height, W, height), new Box(X, Y, W, MathF.Max(H - height - gap, 0f)));

    /// <summary>The column of <paramref name="width"/> on the left, and what is left beside it after <paramref name="gap"/>.</summary>
    public (Box Left, Box Remaining) SplitLeft(float width, float gap = 0f) =>
        (new Box(X, Y, width, H), new Box(X + width + gap, Y, MathF.Max(W - width - gap, 0f), H));

    /// <summary>The column of <paramref name="width"/> on the right, and what is left beside it after <paramref name="gap"/>.</summary>
    public (Box Right, Box Remaining) SplitRight(float width, float gap = 0f) =>
        (new Box(X + W - width, Y, width, H), new Box(X, Y, MathF.Max(W - width - gap, 0f), H));
}

