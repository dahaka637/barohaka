namespace Barohaka.Core.Settings;

/// <summary>Stepping a setting through a list of choices, as a click on a menu value does.</summary>
public static class Steps
{
    /// <summary>The next (or previous) choice after <paramref name="current"/>, wrapping; the first when it is not listed.</summary>
    public static T Cycle<T>(IReadOnlyList<T> values, T current, int direction)
    {
        for (int i = 0; i < values.Count; i++)
        {
            if (EqualityComparer<T>.Default.Equals(values[i], current))
            {
                return values[((i + direction) % values.Count + values.Count) % values.Count];
            }
        }
        return values[0];
    }

    /// <summary>
    /// The next listed value above <paramref name="current"/> (or below, for a negative <paramref name="direction"/>),
    /// wrapping at the ends; <paramref name="values"/> ascending. A value set elsewhere between two steps (a slider)
    /// moves to the neighbouring step, never back to the first.
    /// </summary>
    public static float Cycle(IReadOnlyList<float> values, float current, int direction)
    {
        const float Same = 1e-4f;
        if (direction >= 0)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (values[i] > current + Same)
                {
                    return values[i];
                }
            }
            return values[0];
        }
        for (int i = values.Count - 1; i >= 0; i--)
        {
            if (values[i] < current - Same)
            {
                return values[i];
            }
        }
        return values[^1];
    }
}
