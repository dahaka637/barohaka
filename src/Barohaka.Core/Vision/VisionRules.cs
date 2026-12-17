namespace Barohaka.Core.Vision;

/// <summary>How much lamp light reaches the player, as the visor's panel says it.</summary>
public enum Exposure : byte
{
    /// <summary>In the dark: hard to see.</summary>
    Shadow,

    /// <summary>Half light.</summary>
    Dim,

    /// <summary>Lit: easy to see.</summary>
    Lit,
}

/// <summary>Smart vision's rules: when it goes off by itself, how a body cools in it, how lit the player is.</summary>
public static class VisionRules
{
    /// <summary>A body is cold this long after death, seconds.</summary>
    public const float CoolSeconds = 90f;

    /// <summary>Exposure below this is shadow, from it to <see cref="LitAbove"/> half light, from that on lit.</summary>
    public const float ShadowBelow = 0.15f, LitAbove = 0.45f;

    /// <summary>
    /// The player has a new life (a round's first character, a respawn): the vision starts off, quietly. A living
    /// character other than the last is a new life only when the last is gone (dead, removed) or there was none; switching
    /// to another living crew member, or taking the visor off and on, is not.
    /// </summary>
    public static bool NewLife(bool living, bool sameAsLast, bool lastGone) => living && !sameAsLast && lastGone;

    /// <summary>How cold a body is <paramref name="secondsDead"/> after death, 0 (just died) to 1, fast at first as a body loses its heat.</summary>
    public static float Cold(float secondsDead)
    {
        float t = Math.Clamp(secondsDead / CoolSeconds, 0f, 1f);
        return 1f - (1f - t) * (1f - t);
    }

    /// <summary>The panel's word for an exposure of 0 (dark) to 1 (fully lit).</summary>
    public static Exposure Band(float exposure) => exposure < ShadowBelow ? Exposure.Shadow : exposure < LitAbove ? Exposure.Dim : Exposure.Lit;
}
