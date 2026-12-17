using System.Xml.Linq;
using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;

namespace Barohaka.GameTests;

/// <summary>
/// What the aim reads while a held weapon's magazine holds no round (in a multiplayer client, between the shots of a
/// burst: <c>RoundDefinitions.FromMagazine</c>, docs/03-aim-model.md §2), against the installed game's own content.
/// </summary>
public static class MagazineContentTests
{
    private static readonly string Game = Path.GetFullPath(Path.Combine(Repo.Root, "..", ".."));

    private static bool Is(XElement element, string name) => element.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase);

    private static string? Attribute(XElement element, string name) =>
        element.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;

    private static bool OnUse(XElement effect) => string.Equals(Attribute(effect, "type"), "OnUse", StringComparison.OrdinalIgnoreCase);

    private static string[] List(string? names) =>
        (names ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    [Test]
    public static void Magazines_OfTheGamesAutomaticWeapons_NameTheRoundTheyMakeAsTheyFire()
    {
        XElement[] items = Directory.EnumerateFiles(Path.Combine(Game, "Content", "Items"), "*.xml", SearchOption.AllDirectories)
            .SelectMany(file => XDocument.Load(file).Root!.DescendantsAndSelf())
            .Where(e => Is(e, "Item") && Attribute(e, "identifier") is not null && e.HasElements)
            .ToArray();
        XElement ItemNamed(string identifier) =>
            items.FirstOrDefault(e => Attribute(e, "identifier")!.Equals(identifier, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException(identifier + " is not a game item");

        foreach (string weaponId in new[] { "assaultrifle", "machinepistol", "smgunique", "hmg" })
        {
            XElement weapon = ItemNamed(weaponId);
            // The weapon uses what it holds as it fires: the magazine's own on-use effect runs on every shot.
            XElement ranged = weapon.Elements().Single(e => Is(e, "RangedWeapon"));
            Check.True(ranged.Elements().Any(e => Is(e, "StatusEffect") && OnUse(e)
                && (Attribute(e, "target") ?? "").Contains("Contained", StringComparison.OrdinalIgnoreCase) && e.Elements().Any(u => Is(u, "Use"))),
                $"{weaponId} uses its magazine as it fires");

            string[] takes = weapon.Elements().Where(e => Is(e, "ItemContainer")).SelectMany(c => c.Elements().Where(e => Is(e, "Containable")))
                .SelectMany(c => List(Attribute(c, "items"))).ToArray();
            XElement[] magazines = items.Where(e => e.Elements().Any(c => Is(c, "ItemContainer"))
                && takes.Any(name => name.Equals(Attribute(e, "identifier"), StringComparison.OrdinalIgnoreCase)
                    || List(Attribute(e, "tags")).Contains(name, StringComparer.OrdinalIgnoreCase))).ToArray();
            Check.True(magazines.Length > 0, $"{weaponId} takes a magazine");

            foreach (XElement magazine in magazines)
            {
                // As RoundDefinitions.Makes reads it: the container's first on-use SpawnItem, "identifiers" before "identifier".
                XElement container = magazine.Elements().First(e => Is(e, "ItemContainer"));
                XElement? spawn = container.Elements().Where(e => Is(e, "StatusEffect") && OnUse(e))
                    .SelectMany(e => e.Elements().Where(s => Is(s, "SpawnItem"))).FirstOrDefault();
                string magazineId = Attribute(magazine, "identifier")!;
                Check.True(spawn is not null, $"{magazineId} makes a round when used");
                string roundId = List(Attribute(spawn!, "identifiers") ?? Attribute(spawn!, "identifier"))[0];
                XElement round = ItemNamed(roundId);
                Check.True(round.Elements().Any(e => Is(e, "Projectile")) && round.Elements().Any(e => Is(e, "Body")),
                    $"{magazineId} makes {roundId}, a projectile with a body (RoundTemplate.Read)");
            }
        }
    }
}
