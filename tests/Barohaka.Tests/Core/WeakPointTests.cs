using System.Numerics;
using Barohaka.Core.Targeting;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class WeakPointTests
{
    private static BodyPart Ball(int id, float x, float y, float radius, float multiplier) =>
        new(id, new Vector2(x, y), Vector2.UnitX, 0f, radius, multiplier);

    // A crawler-like body seen from the side: torso at the origin, head ahead of it, a leg below.
    private static readonly BodyPart[] Crawler =
    [
        Ball(0, 0f, 0f, 0.6f, 1f),      // torso (main part)
        Ball(1, 0.9f, 0.1f, 0.3f, 1.5f), // head
        Ball(2, -0.3f, -0.75f, 0.2f, 0.75f), // leg
    ];

    [Test]
    public static void FirstHit_IsThePartTheRoundMeetsFirst()
    {
        BodyPart[] row = [Ball(0, 0f, 0f, 0.5f, 1f), Ball(1, 2f, 0f, 0.5f, 2f)];
        Check.Equal(0, WeakPointSelector.FirstHit(row, new Vector2(1f, 0f), Vector2.UnitX), "coming from the left");
        Check.Equal(1, WeakPointSelector.FirstHit(row, new Vector2(1f, 0f), -Vector2.UnitX), "coming from the right");
        Check.Equal(-1, WeakPointSelector.FirstHit(row, new Vector2(0f, 0.6f), Vector2.UnitX), "passes above both");
    }

    [Test]
    public static void FirstHit_UsesTheCapsuleNotJustItsCentre()
    {
        // A long horizontal capsule: a vertical path far from its centre still strikes it.
        BodyPart[] tail = [new(0, Vector2.Zero, Vector2.UnitX, 2f, 0.2f, 1f)];
        Check.Equal(0, WeakPointSelector.FirstHit(tail, new Vector2(1.9f, 5f), -Vector2.UnitY));
        Check.Equal(-1, WeakPointSelector.FirstHit(tail, new Vector2(2.3f, 5f), -Vector2.UnitY), "beyond the end cap");
        // Along its own axis it is entered at the near end cap, ahead of a ball sitting on that axis behind it.
        BodyPart[] lined = [new(0, Vector2.Zero, Vector2.UnitX, 2f, 0.2f, 1f), Ball(1, 3f, 0f, 0.3f, 5f)];
        Check.Equal(1, WeakPointSelector.FirstHit(lined, Vector2.Zero, -Vector2.UnitX), "from the right the ball comes first");
        Check.Equal(0, WeakPointSelector.FirstHit(lined, Vector2.Zero, Vector2.UnitX), "from the left the capsule comes first");
    }

    /// <summary>A person seen from the side, shots flying along +X (across the path is up): torso x1, head x2, legs x0.5.</summary>
    private static readonly BodyPart[] Person =
    [
        new(0, new Vector2(0f, 0f), Vector2.UnitY, 0.25f, 0.2f, 1f),      // torso (main part): y -0.45..0.45
        Ball(1, 0.02f, 0.58f, 0.13f, 2f),                                 // head: y 0.45..0.71
        new(2, new Vector2(0f, -0.85f), Vector2.UnitY, 0.25f, 0.12f, 0.5f), // legs: y -1.22..-0.48
    ];

    private static readonly Scatter Precise = new(0f, 0f, 0.02f);

    /// <summary>Where across the path (here: height) a choice aims.</summary>
    private static float Height(AimChoice choice, BodyPart[] parts) => Array.Find(parts, p => p.Id == choice.Part).Center.Y + choice.Offset;

    [Test]
    public static void Choose_APreciseShotGoesForTheWeakSpot()
    {
        AimChoice choice = new WeakPointSelector().Choose(Crawler, Vector2.UnitY, Precise, fallback: 0);
        Check.Equal(1, choice.Part, "the head");
        Check.Near(1.5f, choice.Expected, 0.02f, "its multiplier, every round on it");
        Check.Near(1f, choice.HitChance, 0.01f);
    }

    [Test]
    public static void Choose_SlidesFromTheHeadToTheBodyAsTheSpreadGrows()
    {
        AimChoice precise = new WeakPointSelector().Choose(Person, Vector2.UnitX, Precise, fallback: 0);
        Check.Equal(1, precise.Part, "a precise shot: the head");
        Check.Near(0.58f, Height(precise, Person), 0.08f, "on the head");

        // A spread of ±0.2 m there: aimed at the head a third of the rounds would miss or strike the torso; aimed at the
        // neck the top of the spread still covers the head and the rest lands on the torso, none missing.
        var moderate = new Scatter(0.2f, 0f, 0.08f);
        AimChoice neck = new WeakPointSelector().Choose(Person, Vector2.UnitX, moderate, fallback: 0);
        float neckHeight = Height(neck, Person);
        Check.AtLeast(0.38f, neckHeight, "still high on the body");
        Check.AtMost(0.55f, neckHeight, "below the head's centre");
        Check.AtLeast(0.9f, neck.HitChance, "nearly every round on the body");
        Check.AtMost(0.85f, HitChanceAt(Person, 0.58f, moderate), "aimed at the head instead, many rounds would miss");

        // A wild weapon: the centre of mass, everything inside the spread.
        AimChoice wild = new WeakPointSelector().Choose(Person, Vector2.UnitX, new Scatter(1f, 0f, 0.08f), fallback: 0);
        Check.AtMost(0.2f, Height(wild, Person), "well below the head");
        Check.AtLeast(0.85f, wild.HitChance);
    }

    /// <summary>The share of rounds aimed at <paramref name="height"/> that strike the person (head, torso or legs).</summary>
    private static float HitChanceAt(BodyPart[] parts, float height, Scatter scatter)
    {
        Span<float> kernel = stackalloc float[1025];
        const float cell = 0.005f;
        int centre = WeakPointSelector.Kernel(scatter, cell, kernel, out int length);
        float sum = 0f;
        for (int k = 0; k < length; k++)
        {
            if (WeakPointSelector.FirstHit(parts, new Vector2(-5f, height + (k - centre) * cell), Vector2.UnitX) >= 0)
            {
                sum += kernel[k];
            }
        }
        return sum;
    }

    [Test]
    public static void Choose_AvoidsArmorThatCoversTheWeakSpot()
    {
        // Head (x2) with an armor plate (x0.1) in front of it on the left; torso (x1) below.
        BodyPart[] armored =
        [
            Ball(0, 0f, -1f, 0.6f, 1f),
            Ball(1, 0f, 0f, 0.3f, 2f),
            Ball(2, -0.45f, 0f, 0.25f, 0.1f),
        ];
        Scatter typical = Scatter.At(5f, 0f, 0f, 0f, 0f);
        Check.Equal(0, new WeakPointSelector().Choose(armored, Vector2.UnitX, typical, fallback: 0).Part, "the plate faces the shot: the torso");
        Check.Equal(1, new WeakPointSelector().Choose(armored, -Vector2.UnitX, typical, fallback: 0).Part, "the head is open from behind");
    }

    [Test]
    public static void Choose_IsStickyBetweenFarPoints()
    {
        BodyPart[] twins = [Ball(0, 0f, 0f, 0.5f, 1f), Ball(1, 3f, 0f, 0.5f, 0.9f)];
        var selector = new WeakPointSelector();
        Check.Equal(0, selector.Choose(twins, Vector2.UnitY, Precise, fallback: 0).Part);
        twins[1] = twins[1] with { Multiplier = 1.05f };
        Check.Equal(0, selector.Choose(twins, Vector2.UnitY, Precise, fallback: 0).Part, "5% better elsewhere is not worth a switch");
        twins[1] = twins[1] with { Multiplier = 1.5f };
        Check.Equal(1, selector.Choose(twins, Vector2.UnitY, Precise, fallback: 0).Part, "50% better is");
        twins[1] = twins[1] with { Multiplier = 1.05f };
        Check.Equal(1, selector.Choose(twins, Vector2.UnitY, Precise, fallback: 0).Part, "and once chosen it stays while still as good");
    }

    [Test]
    public static void Choose_FallsBackWhenThePartIsGoneOrInputIsBad()
    {
        var selector = new WeakPointSelector();
        selector.Choose(Crawler, Vector2.UnitY, Precise, fallback: 0);
        Check.Equal(0, selector.Choose(Crawler.AsSpan(0, 1), Vector2.UnitY, Precise, fallback: 0).Part, "the head was severed");
        Check.Equal(0, selector.Choose(Crawler, Vector2.Zero, Precise, fallback: 0).Part);
        Check.Equal(-1, selector.Current.Part);
        Check.Equal(7, selector.Choose([], Vector2.UnitY, Precise, fallback: 7).Part);
        Check.Equal(9, selector.Choose(Crawler, Vector2.UnitY, Precise, fallback: 9).Part, "the main part is not among the parts: no baseline");
        Check.Equal(0, selector.Choose(Crawler, Vector2.UnitY, new Scatter(float.NaN, 0f, 0f), fallback: 0).Part);
    }

    [Test]
    public static void Kernel_IsTheGamesSpreadSmoothedByTheError()
    {
        Span<float> kernel = stackalloc float[1025];
        const float cell = 0.01f;
        // One uniform spread of ±0.5 m, no error: flat over the width, nothing outside.
        int centre = WeakPointSelector.Kernel(new Scatter(0.5f, 0f, 0f), cell, kernel, out int length);
        float sum = 0f;
        for (int k = 0; k < length; k++)
        {
            sum += kernel[k];
        }
        Check.Near(1f, sum, 1e-4f, "every round lands somewhere");
        Check.Near(kernel[centre], kernel[centre + 30], 1e-4f, "flat inside");
        Check.Near(0f, kernel[centre + 52], 1e-6f, "nothing outside");
        // Two equal spreads: a triangle, twice as wide, highest in the middle.
        centre = WeakPointSelector.Kernel(new Scatter(0.25f, 0.25f, 0f), cell, kernel, out length);
        Check.Near(2f * kernel[centre + 25], kernel[centre], 2e-3f, "half way out, half as dense");
        // No spread, no error: every round on the aim point.
        centre = WeakPointSelector.Kernel(new Scatter(0f, 0f, 0f), cell, kernel, out length);
        Check.Equal(1, length);
        Check.Near(1f, kernel[centre], 1e-6f);
        // Scatter.At: the spread's half angle over the distance, plus the error.
        Scatter at = Scatter.At(10f, 0.2f, 0f, 0f, 0f);
        Check.Near(10f * MathF.Tan(0.1f), at.LauncherHalf, 1e-5f);
        Check.Near(0.11f, at.Sigma, 1e-5f, "8 cm plus 3 mm per metre");
    }
}
