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
        Check.Equal(0, BodyGeometry.FirstHit(row, new Vector2(1f, 0f), Vector2.UnitX), "coming from the left");
        Check.Equal(1, BodyGeometry.FirstHit(row, new Vector2(1f, 0f), -Vector2.UnitX), "coming from the right");
        Check.Equal(-1, BodyGeometry.FirstHit(row, new Vector2(0f, 0.6f), Vector2.UnitX), "passes above both");
    }

    [Test]
    public static void FirstHit_UsesTheCapsuleNotJustItsCentre()
    {
        // A long horizontal capsule: a vertical path far from its centre still strikes it.
        BodyPart[] tail = [new(0, Vector2.Zero, Vector2.UnitX, 2f, 0.2f, 1f)];
        Check.Equal(0, BodyGeometry.FirstHit(tail, new Vector2(1.9f, 5f), -Vector2.UnitY));
        Check.Equal(-1, BodyGeometry.FirstHit(tail, new Vector2(2.3f, 5f), -Vector2.UnitY), "beyond the end cap");
        // Along its own axis it is entered at the near end cap, ahead of a ball sitting on that axis behind it.
        BodyPart[] lined = [new(0, Vector2.Zero, Vector2.UnitX, 2f, 0.2f, 1f), Ball(1, 3f, 0f, 0.3f, 5f)];
        Check.Equal(1, BodyGeometry.FirstHit(lined, Vector2.Zero, -Vector2.UnitX), "from the right the ball comes first");
        Check.Equal(0, BodyGeometry.FirstHit(lined, Vector2.Zero, Vector2.UnitX), "from the left the capsule comes first");
    }

    /// <summary>A person seen from the side, shots flying along +X (across the path is up): torso x1, head x2, legs x0.5.</summary>
    private static readonly BodyPart[] Person =
    [
        new(0, new Vector2(0f, 0f), Vector2.UnitY, 0.25f, 0.2f, 1f),      // torso (main part): y -0.45..0.45
        Ball(1, 0.02f, 0.58f, 0.13f, 2f),                                 // head: y 0.45..0.71
        new(2, new Vector2(0f, -0.85f), Vector2.UnitY, 0.25f, 0.12f, 0.5f), // legs: y -1.22..-0.48
    ];

    private static readonly Scatter Precise = new(0f, 0f, 0.02f);

    [Test]
    public static void Choose_TakesTheHeadWhenItDoesNearlyAsMuchAsTheBest()
    {
        // As read in play (2026-12-16): a helmet halves the head (0.96), a vest covers the chest (0.66), the waist bare (1.10).
        BodyPart[] Armored(float head) =>
        [
            new(0, new Vector2(0f, 0.15f), Vector2.UnitY, 0.15f, 0.2f, 0.66f),                     // chest: y -0.2..0.5
            new(1, new Vector2(0.02f, 0.63f), Vector2.UnitX, 0f, 0.13f, head, WeakPointSelector.HeadPreference), // head
            new(2, new Vector2(0f, -0.3f), Vector2.UnitY, 0.05f, 0.15f, 1.10f),                     // waist: y -0.5..-0.1
        ];
        AimChoice helmeted = new WeakPointSelector().Choose(Armored(0.96f), Vector2.UnitX, Precise, fallback: 0);
        Check.Equal(1, helmeted.Part, "a helmeted head, nine tenths of the bare waist: the head");
        AimChoice armored = new WeakPointSelector().Choose(Armored(0.6f), Vector2.UnitX, Precise, fallback: 0);
        Check.Equal(2, armored.Part, "a head armor makes far worse gives way to the waist");
    }

    /// <summary>Where across the path (here: height) a choice aims.</summary>
    private static float Height(AimChoice choice, BodyPart[] parts) => Array.Find(parts, p => p.Id == choice.Part).Center.Y + choice.Offset;

    [Test]
    public static void Choose_WithEveryPartAlikeGoesForTheBodysCentreNotItsEdge()
    {
        // As read in play (2026-12-16): a mudraptor under an armor-piercing railgun shell, its armor plates and tail
        // all x1 and its head under a plate: every point on the body scored the same, and the first, the tail's tip, won.
        BodyPart[] even =
        [
            Ball(0, 0f, 0f, 0.5f, 1f),                                   // torso (main part): y -0.5..0.5
            new(1, new Vector2(0f, -1.6f), Vector2.UnitY, 0.6f, 0.25f, 1f), // tail: y -2.45..-0.75
            Ball(2, 0f, 0.8f, 0.3f, 1f),                                 // neck: y 0.5..1.1
        ];
        AimChoice choice = new WeakPointSelector().Choose(even, Vector2.UnitX, Precise, fallback: 0);
        Check.Equal(0, choice.Part, "the torso");
        Check.Near(0f, Height(choice, even), 0.05f, "at the main part's centre");
        Check.Near(1f, choice.HitChance, 0.01f);
    }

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
        int centre = BodyGeometry.Kernel(scatter, cell, kernel, out int length);
        float sum = 0f;
        for (int k = 0; k < length; k++)
        {
            if (BodyGeometry.FirstHit(parts, new Vector2(-5f, height + (k - centre) * cell), Vector2.UnitX) >= 0)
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

    /// <summary>A wall in front of the person (shots along +X) hiding everything above <paramref name="top"/>.</summary>
    private static Func<Vector2, bool> WallAbove(float top) => point => point.Y < top;

    [Test]
    public static void Choose_AimsAtWhatShowsWhenTheWeakSpotIsHidden()
    {
        AimChoice choice = new WeakPointSelector().Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: WallAbove(0.3f));
        Check.True(choice.Part >= 0, "the body shows below the wall: still a target");
        Check.AtMost(0.3f, Height(choice, Person), "not the hidden head: what shows");
        Check.AtLeast(0.95f, choice.HitChance, "the rounds land on the body, not on the wall");
    }

    [Test]
    public static void Choose_TakesAPartsEdgeWhenItsCentreIsHidden()
    {
        // One round body whose centre is behind a wall: only its top 0.2 m shows.
        BodyPart[] ball = [Ball(0, 0f, 0f, 0.6f, 1f)];
        Func<Vector2, bool> above = point => point.Y > 0.4f;
        AimChoice choice = new WeakPointSelector().Choose(ball, Vector2.UnitX, Precise, fallback: 0, inSight: above);
        Check.Equal(0, choice.Part, "the edge that shows is enough");
        Check.AtLeast(0.4f, Height(choice, ball), "aimed at what shows");
    }

    [Test]
    public static void Choose_LeavesAPointThatGoesOutOfSight()
    {
        var selector = new WeakPointSelector();
        Check.Equal(1, selector.Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: static _ => true).Part, "the head while it shows");
        AimChoice hidden = selector.Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: WallAbove(0.3f));
        Check.AtMost(0.3f, Height(hidden, Person), "the head went behind the wall: stickiness does not keep it");
        Check.False(hidden.Glides, "the point it held went out of sight: the aim leaves it at once");
    }

    [Test]
    public static void Choose_GlidesToABetterPointOverTheBody()
    {
        var selector = new WeakPointSelector();
        AimChoice low = selector.Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: WallAbove(0.3f));
        Check.AtMost(0.3f, Height(low, Person));
        Check.False(low.Glides, "the first point: nothing to glide from");
        AimChoice head = selector.Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: static _ => true);
        Check.Equal(1, head.Part, "the head came out: it takes over");
        Check.True(head.Glides, "from a point still in sight, over the body all the way");
        Check.True(selector.Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: static _ => true).Glides, "and staying on it");
    }

    [Test]
    public static void Choose_StepsOverAGapOrSomethingInTheWay()
    {
        BodyPart[] twins = [Ball(0, 0f, 0f, 0.5f, 1f), Ball(1, 3f, 0f, 0.5f, 0.9f)];
        var apart = new WeakPointSelector();
        apart.Choose(twins, Vector2.UnitY, Precise, fallback: 0);
        twins[1] = twins[1] with { Multiplier = 1.5f };
        AimChoice across = apart.Choose(twins, Vector2.UnitY, Precise, fallback: 0);
        Check.Equal(1, across.Part);
        Check.False(across.Glides, "rounds aimed between the two would miss");

        // A narrow beam halfway between the point held and the head: narrower than the tests over the body are apart.
        var person = new WeakPointSelector();
        float low = Height(person.Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: WallAbove(0.3f)), Person);
        float beam = (low + 0.58f) / 2f;
        AimChoice head = person.Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: point => MathF.Abs(point.Y - beam) > 0.04f);
        Check.Equal(1, head.Part, "the head shows: it takes over");
        Check.False(head.Glides, $"the beam at {beam:0.00} lies across the way from {low:0.00}");
    }

    [Test]
    public static void Choose_TestsTheWayItWouldGlideItself()
    {
        // The tests over the body (a first choice tests nothing else), then those of a switch to the head.
        var overBody = new List<float>();
        new WeakPointSelector().Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: point => { overBody.Add(point.Y); return true; });
        var probe = new WeakPointSelector();
        float low = Height(probe.Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: WallAbove(0.3f)), Person);
        var heights = new List<float>();
        AimChoice glided = probe.Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: point => { heights.Add(point.Y); return true; });
        Check.True(glided.Glides);
        float onTheWay = heights.Where(h => h > low + 0.05f && h < Height(glided, Person) - 0.05f && overBody.All(o => MathF.Abs(o - h) > 0.03f))
            .DefaultIfEmpty(float.NaN).First();
        Check.True(float.IsFinite(onTheWay), "a point on the way is tested itself, between the tests over the body");

        // A thin pipe there: the head is taken, but not glided to across it.
        var selector = new WeakPointSelector();
        selector.Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: WallAbove(0.3f));
        AimChoice head = selector.Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: point => MathF.Abs(point.Y - onTheWay) > 0.01f);
        Check.Equal(1, head.Part);
        Check.False(head.Glides, $"a pipe at {onTheWay:0.000} across the way from {low:0.00}");
    }

    [Test]
    public static void Choose_TestsThePointItChoosesBetweenTests()
    {
        // A narrow beam hides a band across the head, narrower than the spacing of the tests over the body: wherever it
        // falls, the point chosen is in sight.
        for (float band = 0.46f; band < 0.72f; band += 0.02f)
        {
            float low = band, high = band + 0.06f;
            int calls = 0;
            Func<Vector2, bool> beam = point => { calls++; return point.Y < low || point.Y > high; };
            AimChoice choice = new WeakPointSelector().Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: beam);
            float at = Height(choice, Person);
            Check.True(choice.Part >= 0 && (at < low || at > high), $"beam {low:0.00}-{high:0.00}: aimed at {at:0.000}");
            Check.AtMost(WeakPointSelector.SightSamples + 4, calls, "a bounded number of rays");
        }
    }

    /// <summary>Where the lock steers for a choice: its part's centre moved across the shot and along it.</summary>
    private static Vector2 Steered(AimChoice choice, BodyPart[] parts, Vector2 direction)
    {
        direction = Vector2.Normalize(direction);
        BodyPart holder = Array.Find(parts, p => p.Id == choice.Part);
        return holder.Center + new Vector2(-direction.Y, direction.X) * choice.Offset + direction * choice.Depth;
    }

    [Test]
    public static void Choose_TestsThePointTheLockSteersAt()
    {
        // The point steered at is tested in sight before it is taken, and the current one is tested again at the next choice.
        var calls = new List<(Vector2 Point, bool Clear)>();
        Func<Vector2, bool> wall = point =>
        {
            bool clear = point.Y < 0.3f;
            calls.Add((point, clear));
            return clear;
        };
        var selector = new WeakPointSelector();
        AimChoice choice = selector.Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: wall);
        Vector2 steered = Steered(choice, Person, Vector2.UnitX);
        Check.True(calls.Exists(c => c.Clear && Vector2.Distance(c.Point, steered) < 1e-3f), "the steered point was tested in sight");
        Check.True(Array.Exists(Person, part => Within(part, steered)), "and lies on the body");

        calls.Clear();
        selector.Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: wall);
        Check.True(calls.Exists(c => Vector2.Distance(c.Point, steered) < 0.01f), "the current point is tested again");
    }

    /// <summary>Where a straight round from <paramref name="muzzle"/> toward <paramref name="aimed"/> first enters the body (1 cm steps).</summary>
    private static Vector2 Meets(BodyPart[] parts, Vector2 muzzle, Vector2 aimed)
    {
        Vector2 step = Vector2.Normalize(aimed - muzzle) * 0.01f;
        for (Vector2 at = muzzle; Vector2.Dot(at - aimed, step) < 0.5f; at += step)
        {
            if (Array.Exists(parts, part => Within(part, at)))
            {
                return at;
            }
        }
        return aimed;
    }

    [Test]
    public static void Choose_AimsWhereTheRoundMeetsTheBodyOnASteepShot()
    {
        // From below and close, through a hatch: shots go nearly straight up a standing person, only the feet show past the
        // ceiling. Rays fan out from the muzzle, so the waist above the foot is seen past the ceiling's edge. The torso held
        // the aim and still spans the feet across the shot: the lock must steer at the foot where the round meets it, not
        // at the torso's centre moved across (the game showed it pulling to the waist, obstructed).
        var muzzle = new Vector2(0.5f, -4f);
        const float ceiling = -1.32f, openLeft = -0.1f, openRight = 0.1f;
        Func<Vector2, bool> hatch = point =>
        {
            float t = (ceiling - muzzle.Y) / (point.Y - muzzle.Y);
            float x = muzzle.X + (point.X - muzzle.X) * t;
            return point.Y <= ceiling || x >= openLeft && x <= openRight;
        };
        BodyPart[] standing =
        [
            new(0, new Vector2(0f, 0f), Vector2.UnitY, 0.25f, 0.2f, 1f),         // torso (main part)
            new(1, new Vector2(0f, -0.85f), Vector2.UnitY, 0.25f, 0.12f, 0.5f), // legs
            Ball(2, 0.06f, -1.22f, 0.08f, 0.5f),                                // foot, its tip forward
        ];
        Vector2 direction = standing[0].Center - muzzle;
        var selector = new WeakPointSelector();
        // From farther away the torso held the aim; then the shooter came under the hatch.
        selector.Choose(standing, new Vector2(-1f, 0.2f), Precise, fallback: 0);
        for (int choice = 0; choice < 3; choice++)
        {
            AimChoice taken = selector.Choose(standing, direction, Precise, fallback: 0, inSight: hatch);
            Check.True(taken.Part >= 0, "the feet show: still a target");
            Vector2 steered = Steered(taken, standing, direction);
            Check.True(hatch(steered), $"choice {choice}: steered at {steered.X:0.00},{steered.Y:0.00}, in sight");
            Check.True(Array.Exists(standing, part => Within(part, steered)), "on the body");
            Vector2 met = Meets(standing, muzzle, steered);
            Check.AtMost(0.1f, Vector2.Distance(met, steered), $"a round aimed there meets the body there, not at {met.X:0.00},{met.Y:0.00} on its way");
        }
    }

    [Test]
    public static void Choose_FindsNoPointWhenAllIsHidden()
    {
        var selector = new WeakPointSelector();
        selector.Choose(Person, Vector2.UnitX, Precise, fallback: 0);
        Check.Equal(-1, selector.Choose(Person, Vector2.UnitX, Precise, fallback: 0, inSight: static _ => false).Part);
        Check.Equal(-1, selector.Current.Part, "the choice is forgotten");
    }

    /// <summary>Whether <paramref name="point"/> lies inside the capsule.</summary>
    private static bool Within(BodyPart part, Vector2 point)
    {
        float along = Math.Clamp(Vector2.Dot(point - part.Center, part.Axis), -part.HalfLength, part.HalfLength);
        return Vector2.Distance(point, part.Center + part.Axis * along) <= part.Radius + 1e-4f;
    }

    [Test]
    public static void Surface_IsWhereRoundsStrikeTheBodySpreadOverIt()
    {
        Span<Vector2> points = stackalloc Vector2[8];
        int count = BodyGeometry.Surface(Person, Vector2.UnitX, points);
        Check.Equal(8, count);
        for (int i = 0; i < count; i++)
        {
            Vector2 point = points[i];
            Check.True(Array.Exists(Person, part => Within(part, point)), $"point {i} lies inside the body");
            if (i > 0)
            {
                Check.True(point.Y > points[i - 1].Y, "spread across it in order");
            }
        }
        Check.AtLeast(1.4f, points[count - 1].Y - points[0].Y, "from the legs to the head");
        Check.Equal(0, BodyGeometry.Surface([], Vector2.UnitX, points));
        Check.Equal(0, BodyGeometry.Surface(Person, Vector2.Zero, points));
    }

    [Test]
    public static void Kernel_IsTheGamesSpreadSmoothedByTheError()
    {
        Span<float> kernel = stackalloc float[1025];
        const float cell = 0.01f;
        // One uniform spread of ±0.5 m, no error: flat over the width, nothing outside.
        int centre = BodyGeometry.Kernel(new Scatter(0.5f, 0f, 0f), cell, kernel, out int length);
        float sum = 0f;
        for (int k = 0; k < length; k++)
        {
            sum += kernel[k];
        }
        Check.Near(1f, sum, 1e-4f, "every round lands somewhere");
        Check.Near(kernel[centre], kernel[centre + 30], 1e-4f, "flat inside");
        Check.Near(0f, kernel[centre + 52], 1e-6f, "nothing outside");
        // Two equal spreads: a triangle, twice as wide, highest in the middle.
        centre = BodyGeometry.Kernel(new Scatter(0.25f, 0.25f, 0f), cell, kernel, out length);
        Check.Near(2f * kernel[centre + 25], kernel[centre], 2e-3f, "half way out, half as dense");
        // No spread, no error: every round on the aim point.
        centre = BodyGeometry.Kernel(new Scatter(0f, 0f, 0f), cell, kernel, out length);
        Check.Equal(1, length);
        Check.Near(1f, kernel[centre], 1e-6f);
        // Scatter.At: the spread's half angle over the distance, plus the error.
        Scatter at = Scatter.At(10f, 0.2f, 0f, 0f, 0f);
        Check.Near(10f * MathF.Tan(0.1f), at.LauncherHalf, 1e-5f);
        Check.Near(0.11f, at.Sigma, 1e-5f, "8 cm plus 3 mm per metre");
    }

    [Test]
    public static void Choosing_DoesNotAllocateOnceWarm()
    {
        // The choice runs for the focus every few ticks, forced at 20 Hz with the target blocked: no garbage per choice.
        var selector = new WeakPointSelector();
        Func<Vector2, bool> sight = static point => point.Y > -0.5f; // the leg behind cover
        var scatter = new Scatter(0.02f, 0.01f, 0.05f);
        selector.Choose(Crawler, Vector2.UnitX, scatter, fallback: 0, sight);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++)
        {
            selector.Choose(Crawler, i % 2 == 0 ? Vector2.UnitX : -Vector2.UnitX, scatter, fallback: 0, sight);
        }
        Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
