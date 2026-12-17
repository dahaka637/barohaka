namespace Barohaka.Core.Diagnostics;

/// <summary>Rolling timing of one named section of per-frame work.</summary>
public sealed class SectionStats
{
    /// <summary>Samples kept per section (about four seconds at 60 Hz).</summary>
    public const int Capacity = 240;

    private readonly float[] samples = new float[Capacity];
    private readonly float[] scratch = new float[Capacity];
    private int count;
    private int next;
    private float pending;
    private bool touched;

    /// <summary>Creates stats for <paramref name="name"/>.</summary>
    public SectionStats(string name) => Name = name;

    /// <summary>Section name shown by the overlay.</summary>
    public string Name { get; }

    /// <summary>
    /// Adds the time of one call to the current tick; <see cref="Commit"/> turns the tick's calls into one sample, so a
    /// section called several times a tick (an update, two hooks and a draw) shows what it costs the tick, not a call.
    /// </summary>
    public void Accumulate(float milliseconds)
    {
        pending += milliseconds;
        touched = true;
    }

    /// <summary>Ends the tick: its calls' time becomes one sample (ticks without a call add none).</summary>
    public void Commit()
    {
        if (touched)
        {
            Add(pending);
        }
        pending = 0f;
        touched = false;
    }

    /// <summary>Adds one sample, milliseconds.</summary>
    public void Add(float milliseconds)
    {
        samples[next] = milliseconds;
        next = (next + 1) % Capacity;
        count = Math.Min(count + 1, Capacity);
    }

    /// <summary>Mean, 95th percentile and maximum of the kept samples, milliseconds. Allocation-free.</summary>
    public (float Mean, float P95, float Max) Summarize()
    {
        if (count == 0)
        {
            return (0f, 0f, 0f);
        }
        Array.Copy(samples, scratch, count);
        Array.Sort(scratch, 0, count);
        float sum = 0f;
        for (int i = 0; i < count; i++)
        {
            sum += scratch[i];
        }
        // Nearest rank: the smallest sample with at least 95% of them at or below it.
        int rank = (int)MathF.Ceiling(count * 0.95f);
        return (sum / count, scratch[Math.Max(rank, 1) - 1], scratch[count - 1]);
    }
}

/// <summary>A fixed set of sections, registered at startup. Timing itself is done by the adapter with a stopwatch.</summary>
public sealed class SectionProfiler
{
    private readonly List<SectionStats> sections = [];

    /// <summary>All sections in registration order.</summary>
    public IReadOnlyList<SectionStats> Sections => sections;

    /// <summary>Registers (or returns) the section called <paramref name="name"/>.</summary>
    public SectionStats Section(string name)
    {
        foreach (SectionStats section in sections)
        {
            if (section.Name == name)
            {
                return section;
            }
        }
        var created = new SectionStats(name);
        sections.Add(created);
        return created;
    }
}
