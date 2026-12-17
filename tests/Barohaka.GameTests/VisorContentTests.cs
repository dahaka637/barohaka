using System.Reflection;
using System.Xml.Linq;
using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;

namespace Barohaka.GameTests;

/// <summary>The headset's content (docs/adr/0014) against the installed game's own content: what it points at must exist.</summary>
public static class VisorContentTests
{
    private static readonly string Game = Path.GetFullPath(Path.Combine(Repo.Root, "..", ".."));

    private static readonly Lazy<XElement[]> Vanilla = new(() => Directory
        .EnumerateFiles(Path.Combine(Game, "Content", "Items"), "*.xml", SearchOption.AllDirectories)
        .Select(file => XDocument.Load(file).Root!)
        .ToArray());

    private static XElement Item() => XDocument.Load(Repo.Path("content", "visor", "barohaka.xml")).Root!.Element("Item")!;

    private static XElement GameFile(params string[] path) => XDocument.Load(Path.Combine(Game, "Content", Path.Combine(path))).Root!;

    private static float Number(XElement element, string attribute) =>
        float.Parse(element.Attribute(attribute)!.Value, System.Globalization.CultureInfo.InvariantCulture);

    [Test]
    public static void Item_PointsAtTheGamesOwnArtSoundsAndMaterials()
    {
        XElement item = Item();
        Check.Equal("barohaka", item.Attribute("identifier")?.Value);

        foreach (XAttribute file in item.Descendants().Attributes().Where(a => a.Name.LocalName is "texture" or "file"))
        {
            Check.True(File.Exists(Located(file.Value)), $"{file.Value} is in the package or the game");
        }
        // Every sprite cut from the headset's own atlas lies inside it and has art in it.
        foreach (XElement sprite in item.Descendants().Where(e => e.Attribute("texture")?.Value.StartsWith("%ModDir%", StringComparison.Ordinal) == true))
        {
            string where = Located(sprite.Attribute("texture")!.Value);
            int[] rect = sprite.Attribute("sourcerect")!.Value.Split(',').Select(int.Parse).ToArray();
            var (width, height, opaque) = Pixels(where, rect);
            Check.True(rect[0] >= 0 && rect[1] >= 0 && rect[0] + rect[2] <= width && rect[1] + rect[3] <= height,
                $"{sprite.Attribute("name")?.Value ?? sprite.Name.LocalName} {string.Join(",", rect)} inside {width}x{height}");
            Check.AtLeast(0.05f, opaque, $"{sprite.Name.LocalName} {string.Join(",", rect)} has art in it");
        }

        IEnumerable<XElement> vanilla = Vanilla.Value.SelectMany(root => root.DescendantsAndSelf());
        HashSet<string> items = vanilla.Where(e => e.Name.LocalName == "Item").Select(e => e.Attribute("identifier")?.Value)
            .OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        Check.False(items.Contains("barohaka"), "the identifier is Barohaka's alone");
        foreach (string material in item.Element("Deconstruct")!.Elements("Item").Select(e => e.Attribute("identifier")!.Value))
        {
            Check.True(items.Contains(material), $"material {material} is a game item");
        }
    }

    [Test]
    public static void Item_IsAdvancedMilitaryGearForCrewsTheStationTrusts()
    {
        // docs/adr/0017. The stores the game's own items are sold at.
        HashSet<string> stores = Vanilla.Value.SelectMany(root => root.Descendants("Price")).Select(e => e.Attribute("storeidentifier")?.Value)
            .OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        XElement[] sold = Item().Element("Price")!.Elements("Price").ToArray();
        string Store(XElement price) => price.Attribute("storeidentifier")!.Value;
        Check.Equal("merchantarmory|merchantmilitary", string.Join("|", sold.Select(Store).Order(StringComparer.Ordinal)),
            "the armory and the military merchant alone");

        // Whoever owns the station asks for its own trust: the game keeps an item locked at a station whose owner the
        // requirement leaves out (Store.ReputationRequirementsMet), so every faction that owns stations is named, alike.
        string owners = string.Join("|", GameFile("Map", "factions.xml").Descendants("Faction")
            .Where(f => f.Attribute("controlledoutpostpercentage") is not null)
            .Select(f => f.Attribute("identifier")!.Value).Order(StringComparer.Ordinal));
        Check.Equal("coalition|separatists", owners, "the factions that own stations");
        foreach (XElement price in sold)
        {
            Check.True(stores.Contains(Store(price)), $"store {Store(price)} sells the game's items");
            XElement[] trust = price.Elements("Reputation").ToArray();
            Check.Equal(owners, string.Join("|", trust.Select(r => r.Attribute("faction")!.Value).Order(StringComparer.Ordinal)), Store(price));
            Check.Equal(1, trust.Select(r => r.Attribute("min")!.Value).Distinct().Count(), $"{Store(price)}: alike whoever owns the station");
        }

        // From the start, an armory has a single one for the whole campaign (the game keeps the count in the save); from
        // the Europan Ridge on, the military merchant keeps one or two in stock.
        XElement armory = sold.Single(p => Store(p) == "merchantarmory");
        XElement military = sold.Single(p => Store(p) == "merchantmilitary");
        Check.True(armory.Attribute("minleveldifficulty") is null, "the armory from the start");
        Check.Equal("1", armory.Attribute("lifetimeavailable")?.Value, "one for the whole campaign");
        Check.Equal("1", armory.Attribute("maxavailable")?.Value, "in stock at once");
        string ridge = GameFile("Map", "Biomes", "Biomes.xml").Descendants("Biome")
            .Single(b => b.Attribute("identifier")?.Value == "europanridge").Attribute("mindifficulty")!.Value;
        Check.Equal(ridge, military.Attribute("minleveldifficulty")?.Value, "the military merchant from the Europan Ridge");
        Check.True(military.Attribute("lifetimeavailable") is null, "restocked");
        Check.AtLeast(1f, Number(military, "maxavailable"));

        // The armory's single one is dearer and asks less trust than the military's regular supply, which asks as much as
        // the game's rifle blueprint (military gear).
        float Trust(XElement price) => Number(price.Elements("Reputation").First(), "min");
        Check.True(Number(armory, "multiplier") > Number(military, "multiplier"), "the armory's dearer");
        Check.True(Trust(armory) < Trust(military), "and asks less trust");
        XElement rifle = Vanilla.Value.SelectMany(root => root.Descendants("Item")).Single(i => i.Attribute("identifier")?.Value == "rifleblueprint");
        Check.Equal(rifle.Descendants("Reputation").Select(r => Number(r, "min")).Max(), Trust(military), "as much as the rifle blueprint");
    }

    [Test]
    public static void Item_IsRareLootInTheSecurityCabinetsOfWrecksPiratesAndAbandonedOutposts()
    {
        HashSet<string> tags = GameFile("ContainerTags.xml").Descendants("ContainerTag").Select(t => t.Attribute("identifier")!.Value)
            .ToHashSet(StringComparer.Ordinal);
        XElement loot = Item().Elements("PreferredContainer").Single(p => p.Attribute("spawnprobability") is not null);
        foreach (string tag in loot.Attribute("secondary")!.Value.Split(','))
        {
            Check.True(tags.Contains(tag), $"{tag} is the game's container");
            Check.True(tag.EndsWith("secarmcab", StringComparison.Ordinal), $"{tag}: a security cabinet");
        }
        Check.Equal("1", loot.Attribute("amount")?.Value);
        // As likely as the game's weapon blueprints.
        XElement blueprint = Vanilla.Value.SelectMany(root => root.Descendants("Item")).Single(i => i.Attribute("identifier")?.Value == "machinepistolblueprint");
        Check.Equal(Number(blueprint.Elements("PreferredContainer").Single(p => p.Attribute("spawnprobability") is not null), "spawnprobability"),
            Number(loot, "spawnprobability"));
    }

    [Test]
    public static void Perk_PutsAVisorAboardForEachPlayerAsTheGamesArmoryPerksDo()
    {
        // Written as the game's own (Content/disembarkperks.xml), listed in the package as the game's content type
        // (DisembarkPerkFile: "DisembarkPerk"), with a behavior the game loads.
        XElement vanilla = GameFile("disembarkperks.xml");
        XElement root = XDocument.Load(Repo.Path("content", "visor", "perks.xml")).Root!;
        Check.Equal(vanilla.Name.LocalName, root.Name.LocalName);
        var game = GameContext.Instance.Load("Barotrauma.dll");
        Check.True(game.GetType("Barotrauma.DisembarkPerkFile") is not null, "the game's DisembarkPerk content type");
        XElement perk = root.Elements("DisembarkPerk").Single();
        Check.Equal("barohakavisors", perk.Attribute("identifier")?.Value, "the identifier its texts name");
        Check.False(vanilla.Elements("DisembarkPerk").Any(p => p.Attribute("identifier")?.Value == "barohakavisors"), "its own identifier");

        // In the armory, priced as the game's Long Range.
        XElement longRange = vanilla.Elements("DisembarkPerk").Single(p => p.Attribute("identifier")?.Value == "armorylongrange");
        Check.Equal(longRange.Attribute("sortcategory")!.Value, perk.Attribute("sortcategory")?.Value);
        Check.Equal(longRange.Attribute("cost")!.Value, perk.Attribute("cost")?.Value);

        XElement spawn = perk.Elements().Single();
        Check.True(game.GetType($"Barotrauma.PerkBehaviors.{spawn.Name.LocalName}") is not null, $"{spawn.Name.LocalName} is the game's");
        Check.Equal("barohaka", spawn.Attribute("identifier")?.Value);
        Check.Equal(1f, Number(spawn, "perplayer"), "one for each player");
        Check.Equal(1f, Number(spawn, "MinAmount"), "and one alone");
    }

    /// <summary>A content path: the package's own files (%ModDir%) are the repository's content/visor, the rest the game's.</summary>
    private static string Located(string path) => path.StartsWith("%ModDir%/visor/", StringComparison.Ordinal)
        ? Repo.Path("content", "visor", path["%ModDir%/visor/".Length..])
        : Path.Combine(Game, path);

    /// <summary>A PNG's size and the share of the rectangle's pixels that are not transparent.</summary>
    private static (int Width, int Height, float Opaque) Pixels(string png, int[] rect)
    {
        var (width, height, rgba) = ReadPng(png);
        int opaque = 0, total = 0;
        for (int y = Math.Max(0, rect[1]); y < Math.Min(height, rect[1] + rect[3]); y++)
        {
            for (int x = Math.Max(0, rect[0]); x < Math.Min(width, rect[0] + rect[2]); x++)
            {
                total++;
                opaque += rgba[(y * width + x) * 4 + 3] > 128 ? 1 : 0;
            }
        }
        return (width, height, total == 0 ? 0 : (float)opaque / total);
    }

    /// <summary>An 8-bit RGBA, non-interlaced PNG (what tools/art/visor_atlas.py writes), decoded.</summary>
    private static (int Width, int Height, byte[] Rgba) ReadPng(string path)
    {
        byte[] file = File.ReadAllBytes(path);
        static int Int(byte[] b, int at) => b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3];
        int width = Int(file, 16), height = Int(file, 20);
        Check.True(file[24] == 8 && file[25] == 6 && file[28] == 0, $"{path}: 8-bit RGBA, not interlaced");
        using var idat = new MemoryStream();
        for (int at = 8; at < file.Length;)
        {
            int length = Int(file, at);
            string type = System.Text.Encoding.ASCII.GetString(file, at + 4, 4);
            if (type == "IDAT")
            {
                idat.Write(file, at + 8, length);
            }
            at += 12 + length;
        }
        idat.Position = 0;
        using var inflated = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(idat, System.IO.Compression.CompressionMode.Decompress))
        {
            zlib.CopyTo(inflated);
        }
        byte[] raw = inflated.ToArray();
        int stride = width * 4;
        byte[] rgba = new byte[stride * height];
        for (int y = 0; y < height; y++)
        {
            byte filter = raw[y * (stride + 1)];
            for (int x = 0; x < stride; x++)
            {
                int value = raw[y * (stride + 1) + 1 + x];
                int left = x >= 4 ? rgba[y * stride + x - 4] : 0;
                int up = y > 0 ? rgba[(y - 1) * stride + x] : 0;
                int corner = x >= 4 && y > 0 ? rgba[(y - 1) * stride + x - 4] : 0;
                int predicted = filter switch
                {
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => Paeth(left, up, corner),
                    _ => 0,
                };
                rgba[y * stride + x] = (byte)(value + predicted);
            }
        }
        return (width, height, rgba);

        static int Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }
    }

    [Test]
    public static void Texts_NameEveryGameLanguageOnce()
    {
        string[] game = Directory.EnumerateDirectories(Path.Combine(Game, "Content", "Texts"))
            .Select(folder => Directory.EnumerateFiles(folder, "*Vanilla.xml").FirstOrDefault())
            .OfType<string>()
            .Select(file => XDocument.Load(file).Root!.Attribute("language")!.Value)
            .Order(StringComparer.Ordinal)
            .ToArray();
        XElement[] ours = Directory.EnumerateFiles(Repo.Path("content", "texts"), "*.xml")
            .Select(file => XDocument.Load(file).Root!)
            .ToArray();
        Check.Equal(string.Join("|", game), string.Join("|", ours.Select(t => t.Attribute("language")!.Value).Order(StringComparer.Ordinal)));
        foreach (XElement text in ours)
        {
            Check.True(text.Element("entityname.barohaka")?.Value.Contains("Barohaka", StringComparison.Ordinal) == true,
                $"{text.Attribute("language")!.Value} names the visor Barohaka");
            Check.True(!string.IsNullOrWhiteSpace(text.Element("entitydescription.barohaka")?.Value), $"{text.Attribute("language")!.Value} describes it");
            Check.True(!string.IsNullOrWhiteSpace(text.Element("afflictionname.barohaka_enhancedvision")?.Value), $"{text.Attribute("language")!.Value} names enhanced vision");
            Check.True(!string.IsNullOrWhiteSpace(text.Element("afflictiondescription.barohaka_enhancedvision")?.Value), $"{text.Attribute("language")!.Value} describes it");
            Check.True(text.Element("disembarkperk.barohakavisors")?.Value.Contains("Barohaka", StringComparison.Ordinal) == true,
                $"{text.Attribute("language")!.Value} names the visors' perk");
            Check.True(text.Element("disembarkperkdescription.barohakavisors")?.Value.Contains("Barohaka", StringComparison.Ordinal) == true,
                $"{text.Attribute("language")!.Value} describes it");
        }
    }

    [Test]
    public static void EnhancedVision_IsABuffOnTheGamesOwnSpreadStat()
    {
        // As the game's own afflictions are written (Content/Afflictions.xml): an Afflictions root of Affliction elements.
        XElement vanilla = XDocument.Load(Path.Combine(Game, "Content", "Afflictions.xml")).Root!;
        XElement root = XDocument.Load(Repo.Path("content", "visor", "afflictions.xml")).Root!;
        Check.Equal(vanilla.Name.LocalName, root.Name.LocalName);
        XElement buff = root.Elements("Affliction").Single();
        Check.Equal("barohaka_enhancedvision", buff.Attribute("identifier")?.Value, "the identifier the mod gives and takes");
        Check.Equal("true", buff.Attribute("isbuff")?.Value, "a buff: never healed at a clinic");
        Check.Equal("false", buff.Attribute("limbspecific")?.Value, "the character's, not a limb's");
        Check.Equal("true", buff.Attribute("resetbetweenrounds")?.Value, "never saved with a character (CharacterHealth.Save skips it)");
        string[] vanillaTypes = vanilla.Elements().Select(e => e.Attribute("type")?.Value).OfType<string>().ToArray();
        Check.False(vanillaTypes.Contains(buff.Attribute("type")?.Value, StringComparer.OrdinalIgnoreCase), "a type of its own: no effect acting on a type reaches it");
        Check.False(vanilla.Elements().Any(e => string.Equals(e.Attribute("identifier")?.Value, "barohaka_enhancedvision", StringComparison.OrdinalIgnoreCase)));

        // One effect over the whole strength, never decaying: any strength gives the whole stat.
        float max = float.Parse(buff.Attribute("maxstrength")!.Value, System.Globalization.CultureInfo.InvariantCulture);
        XElement effect = buff.Elements("Effect").Single();
        Check.Equal(0f, float.Parse(effect.Attribute("minstrength")!.Value, System.Globalization.CultureInfo.InvariantCulture));
        Check.Equal(max, float.Parse(effect.Attribute("maxstrength")!.Value, System.Globalization.CultureInfo.InvariantCulture));
        Check.True(effect.Attribute("strengthchange") is null, "it never decays: the mod takes it away");
        // Each stat as the game's own enum names it, flat over the whole strength.
        Type statTypes = GameContext.Instance.Load("Barotrauma.dll").GetType("Barotrauma.StatTypes", throwOnError: true)!;
        var stats = new Dictionary<string, float>();
        foreach (XElement stat in effect.Elements("StatValue"))
        {
            Check.True(Enum.TryParse(statTypes, stat.Attribute("stattype")!.Value, ignoreCase: true, out object? parsed), $"{stat.Attribute("stattype")!.Value} is the game's stat");
            Check.True(stat.Attribute("minvalue") is null && stat.Attribute("maxvalue") is null, "a flat value");
            stats.Add(parsed!.ToString()!, float.Parse(stat.Attribute("value")!.Value, System.Globalization.CultureInfo.InvariantCulture));
        }
        Check.Equal(3, stats.Count);
        // The stat RangedWeapon.GetSpread divides by.
        Check.AtLeast(0.1f, stats["RangedSpreadReduction"], "the game's spread stat");
        // Added to the character's own weapons skill (Character.GetSkillLevel), which sets a turret's spring and top speed;
        // on the game's own scale for a buff (the captain's deputy gives +20).
        Check.Equal(25f, stats["WeaponsSkillBonus"], "the weapons skill the visor adds");
        Type identifier = GameContext.Instance.Load("BarotraumaCore.dll").GetType("Barotrauma.Identifier", throwOnError: true)!;
        MethodInfo skillStat = GameContext.Instance.Load("Barotrauma.dll").GetType("Barotrauma.Character", throwOnError: true)!
            .GetMethod("GetSkillStatType", BindingFlags.NonPublic | BindingFlags.Static, [identifier])!;
        Check.Equal("WeaponsSkillBonus", skillStat.Invoke(null, [Activator.CreateInstance(identifier, "weapons")])!.ToString(),
            "the stat GetSkillLevel adds to the weapons skill");
        // Added to the helm skill, which sets how fast the helm answers the stick and the autopilot's top speed (Steering),
        // as much as the captain's deputy adds.
        Check.Equal(20f, stats["HelmSkillBonus"], "the helm skill the visor adds");
        Check.Equal("HelmSkillBonus", skillStat.Invoke(null, [Activator.CreateInstance(identifier, "helm")])!.ToString(),
            "the stat GetSkillLevel adds to the helm skill");

        // Shown to its player alone, by the health bar: the player's own threshold is the game's (no attribute); the
        // health window places such an affliction on its indicator limb, which "None" is not (the window leaves it out);
        // others, the health scanner and the clinic wait for thresholds above its strength.
        Check.True(buff.Attribute("showiconthreshold") is null, "its player sees its icon");
        Type limbTypes = GameContext.Instance.Load("Barotrauma.dll").GetType("Barotrauma.LimbType", throwOnError: true)!;
        Check.True(Enum.TryParse(limbTypes, buff.Attribute("indicatorlimb")!.Value, ignoreCase: false, out object? limb) && limb!.ToString() == "None",
            "on no body part in the health window");
        foreach (string threshold in new[] { "showicontoothersthreshold", "showinhealthscannerthreshold" })
        {
            Check.True(buff.Attribute(threshold) is { } value && float.Parse(value.Value, System.Globalization.CultureInfo.InvariantCulture) > max,
                $"{threshold} above its strength: never shown to others");
        }

        // Its icon: the visor's emblem, built by tools/art/vision_icon.py, a whole cell with art in it.
        XElement icon = buff.Element("icon")!;
        int[] rect = icon.Attribute("sourcerect")!.Value.Split(',').Select(int.Parse).ToArray();
        var (width, height, opaque) = Pixels(Located(icon.Attribute("texture")!.Value), rect);
        Check.True(rect[0] >= 0 && rect[1] >= 0 && rect[0] + rect[2] <= width && rect[1] + rect[3] <= height, "the icon lies inside its texture");
        Check.AtLeast(0.4f, opaque, "and is a shield filling its cell");
        Check.True(icon.Attribute("color") is not null, "tinted, as the game's own icons are");
    }

    [Test]
    public static void OnlyTheDuctBlock_IsADoorHiddenFromTheStatusMonitor()
    {
        foreach (XElement item in GameFile("Items", "Door", "doors.xml").Elements().Where(e => e.Element("Door") is not null))
        {
            string id = item.Attribute("identifier")!.Value;
            bool shown = !string.Equals(item.Attribute("showinstatusmonitor")?.Value, "false", StringComparison.OrdinalIgnoreCase);
            Check.Equal(!id.Contains("ductblock", StringComparison.Ordinal), shown, $"{id}: a door to a player is on the status monitor");
        }
    }

    [Test]
    public static void TheSettingsPage_UsesStylesTheGameHas()
    {
        XElement style = GameFile("UI", "style.xml");
        foreach (string name in new[] { "GUISlider", "GUITextBoxNoIcon" })
        {
            Check.True(style.Descendants().Any(e => e.Name.LocalName == name), $"{name} is a style of the game's own");
        }
    }
}
