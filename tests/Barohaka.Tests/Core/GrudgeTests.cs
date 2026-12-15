using Barohaka.Core.Targeting;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class GrudgeTests
{
    [Test]
    public static void OneBlow_IsForgivenAfterTheCooldown()
    {
        var book = new GrudgeBook<string>();
        Check.False(book.Note("ally", 10, 8f, theyStruck: true));
        Check.Equal(Grudge.Temporary, book.Of("ally", 10 + GrudgeBook<string>.CooldownSeconds - 1));
        Check.Equal(Grudge.None, book.Of("ally", 10 + GrudgeBook<string>.CooldownSeconds + 1));
        Check.Equal(Grudge.None, book.Of("someone else", 11));
    }

    [Test]
    public static void AStreamOfHits_IsOneIncident()
    {
        var book = new GrudgeBook<string>();
        for (double t = 0; t < 5; t += 0.1)
        {
            book.Note("flamer", t, 0.2f, theyStruck: true);
        }
        Check.Equal(Grudge.Temporary, book.Of("flamer", 5), "five seconds of small burns: one incident, little damage");
    }

    [Test]
    public static void Persisting_Lasts()
    {
        var book = new GrudgeBook<string>();
        book.Note("ally", 0, 5f, theyStruck: true);
        book.Note("ally", 5, 5f, theyStruck: true);
        Check.True(book.Note("ally", 10, 5f, theyStruck: true), "the third incident within the window");
        Check.Equal(Grudge.Lasting, book.Of("ally", 1000));
    }

    [Test]
    public static void HeavyDamage_LastsOnlyWhenItGoesOn()
    {
        var book = new GrudgeBook<string>();
        Check.False(book.Note("ally", 0, GrudgeBook<string>.DamageToLast + 20f, theyStruck: true), "one bad accident (a blast) is still one incident");
        Check.Equal(Grudge.Temporary, book.Of("ally", 1));
        Check.Equal(Grudge.None, book.Of("ally", GrudgeBook<string>.CooldownSeconds + 1));
        Check.True(book.Note("ally", 10, 5f, theyStruck: true), "a second one, the damage between them over the line");
        Check.Equal(Grudge.Lasting, book.Of("ally", 500));
    }

    [Test]
    public static void Mutual_Lasts()
    {
        var book = new GrudgeBook<string>();
        book.Note("ally", 0, 5f, theyStruck: true);
        Check.True(book.Note("ally", 8, 5f, theyStruck: false), "the player struck back");
    }

    [Test]
    public static void ThePlayersOwnBlows_LastOnlyWhenDeliberate()
    {
        var book = new GrudgeBook<string>();
        book.Note("ally", 0, 5f, theyStruck: false);
        book.Note("ally", 5, 5f, theyStruck: false);
        Check.Equal(Grudge.None, book.Of("ally", 6), "two of the player's blows: maybe an accident");
        Check.True(book.Note("ally", 10, 5f, theyStruck: false));
        Check.Equal(Grudge.Lasting, book.Of("ally", 11));
    }

    [Test]
    public static void PresumedBlows_NeedToAgree()
    {
        var book = new GrudgeBook<string>();
        book.Note("ally", 0, 30f, theyStruck: true, certain: false);
        Check.Equal(Grudge.None, book.Of("ally", 1), "one presumed melee blow alone: maybe someone else's doing");
        book.Note("ally", 5, 10f, theyStruck: true, certain: false);
        Check.Equal(Grudge.Lasting, book.Of("ally", 6), "two presumed blows agree, 40 damage between them");

        var other = new GrudgeBook<string>();
        other.Note("ally", 0, 5f, theyStruck: true, certain: false);
        Check.False(other.Note("ally", 3, 5f, theyStruck: false), "a presumed blow never makes it mutual");
        other.Note("ally", 10, 5f, theyStruck: true, certain: false);
        Check.Equal(Grudge.Temporary, other.Of("ally", 11));
        Check.False(other.Of("ally", 11) == Grudge.Lasting);
    }

    [Test]
    public static void PresumedBlows_CountHalfTowardPersistence()
    {
        var book = new GrudgeBook<string>();
        for (int i = 0; i < 5; i++)
        {
            book.Note("gunner", i * 3, 2f, theyStruck: true, certain: false);
        }
        Check.Equal(Grudge.Temporary, book.Of("gunner", 13), "five stray turret rounds: two and a half, hostile a while");
        book.Note("gunner", 15, 2f, theyStruck: true, certain: false);
        Check.Equal(Grudge.Lasting, book.Of("gunner", 16), "the sixth: three");
        Check.Equal(1, book.Active(16));
    }

    [Test]
    public static void Active_CountsOnlyThoseHostileNow()
    {
        var book = new GrudgeBook<string>();
        book.Note("struck me", 0, 5f, theyStruck: true);
        book.Note("i struck", 0, 5f, theyStruck: false);
        book.Note("presumed once", 0, 5f, theyStruck: true, certain: false);
        Check.Equal(3, book.Count);
        Check.Equal(1, book.Active(1), "only the one who struck the player is hostile");
        Check.Equal(0, book.Active(GrudgeBook<string>.CooldownSeconds + 1));
    }

    [Test]
    public static void ThePlayersPresumedBlows_CountHalfAndNeverMutual()
    {
        var book = new GrudgeBook<string>();
        book.Note("ally", 0, 5f, theyStruck: true);
        Check.False(book.Note("ally", 3, 5f, theyStruck: false, certain: false), "a presumed blow of the player's never makes it mutual");
        book.Note("ally", 6, 5f, theyStruck: false, certain: false);
        book.Note("ally", 9, 5f, theyStruck: false, certain: false);
        Check.False(book.Of("ally", 10) == Grudge.Lasting, "three presumed blows of the player's are one and a half");
        book.Note("ally", 12, 5f, theyStruck: false);
        book.Note("ally", 15, 5f, theyStruck: false);
        Check.Equal(Grudge.Lasting, book.Of("ally", 16), "two certain and three presumed: three and a half");
    }

    [Test]
    public static void Clear_AndPrune_Forget()
    {
        var book = new GrudgeBook<string>();
        book.Note("ally", 0, 50f, theyStruck: true);
        book.Note("gone", 0, 1f, theyStruck: true);
        book.Prune(key => key == "gone", 1);
        Check.Equal(1, book.Count);
        book.Clear();
        Check.Equal(Grudge.None, book.Of("ally", 1));
        Check.Equal(0, book.Count);
    }
}
