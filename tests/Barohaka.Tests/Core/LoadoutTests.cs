using System.Text;
using Barohaka.Core.Loadouts;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class LoadoutTests
{
    /// <summary>A diving suit with its tank, a backpack holding a loaded rifle and bandages, a stack of rounds, a helmet.</summary>
    private static List<LoadoutItem> Kit() =>
    [
        new() { Id = "divingsuit", Slot = 5, Worn = "OuterClothes", Contents = [new() { Id = "oxygentank" }] },
        new() { Id = "ballistichelmet1", Slot = 3, Worn = "Head", Quality = 2 },
        new()
        {
            Id = "backpack", Slot = 1, Worn = "Bag", Contents =
            [
                new() { Id = "assaultrifle", Slot = 0, Contents = [new() { Id = "assaultriflemagazine" }, new() { Id = "flashlight", Container = 1 }] },
                new() { Id = "antibleeding1", Slot = 3, Count = 8 },
            ],
        },
        new() { Id = "riflebullet", Slot = 9, Count = 12 },
    ];

    private static string Describe(IEnumerable<LoadoutItem> items) =>
        string.Join(";", items.Select(i => $"{i.Id}@{i.Container}.{i.Slot}x{i.Count}q{i.Quality}[{Describe(i.Contents)}]"));

    [Test]
    public static void Total_CountsStacksAndContents()
    {
        Check.Equal(2, Kit()[0].Total);
        Check.Equal(1 + 3 + 8, Kit()[2].Total);
        Check.Equal(2 + 1 + 12 + 12, Kit().Sum(i => i.Total));
        Check.True(Kit()[0].IsEquipped);
        Check.False(Kit()[3].IsEquipped);
    }

    [Test]
    public static void Payload_RoundTripsTheTree()
    {
        Check.True(LoadoutProtocol.TryBuild(7, Kit(), out string command));
        string[] parts = command.Split(' ');
        Check.Equal(3, parts.Length, "one argument for the whole tree: the console splits on spaces");
        Check.Equal(LoadoutProtocol.Command, parts[0]);
        Check.False(parts[2].Any(c => c is '"' or '\\'), "nothing the console would read as quoting");
        Check.True(LoadoutProtocol.TryParse(parts[1..], out int ticket, out List<LoadoutItem> items));
        Check.Equal(7, ticket);
        Check.Equal(Describe(Kit()), Describe(items));
    }

    [Test]
    public static void Payload_CarriesAnEmptyLoadout()
    {
        Check.True(LoadoutProtocol.TryBuild(1, [], out string command));
        Check.True(LoadoutProtocol.TryParse(command.Split(' ')[1..], out _, out List<LoadoutItem> items));
        Check.Equal(0, items.Count);
    }

    [Test]
    public static void Payload_KeepsIdentifiersWithSpacesAndCommas()
    {
        List<LoadoutItem> odd = [new() { Id = "mod item, mk 2", Slot = 2 }];
        Check.True(LoadoutProtocol.TryEncode(odd, out string payload));
        Check.True(LoadoutProtocol.TryDecode(payload, out List<LoadoutItem> back));
        Check.Equal("mod item, mk 2", back[0].Id);
    }

    [Test]
    public static void Payload_RefusesWhatCannotTravel()
    {
        Check.False(LoadoutProtocol.TryEncode([new() { Id = "a\nb" }], out _), "a newline would split the entry");
        Check.False(LoadoutProtocol.TryEncode([new() { Id = " " }], out _));
        Check.False(LoadoutProtocol.TryEncode([new() { Id = "x", Count = 0 }], out _));
        Check.False(LoadoutProtocol.TryEncode([new() { Id = "x", Count = LoadoutProtocol.MaxCount, Contents = [new() { Id = "y", Count = LoadoutProtocol.MaxCount }] }], out _),
            "a stack of full containers counts every item in them");
        LoadoutItem deep = new() { Id = "x" };
        LoadoutItem leaf = deep;
        for (int i = 0; i < LoadoutProtocol.MaxDepth; i++)
        {
            leaf.Contents.Add(new() { Id = "x" });
            leaf = leaf.Contents[0];
        }
        Check.False(LoadoutProtocol.TryEncode([deep], out _));
    }

    [Test]
    public static void Payload_RefusesNestedStacksThatMultiplyPastTheLimit()
    {
        // Six legal lines whose true total (2·100⁵ items) wraps a 32-bit count to a negative number.
        string chain = "1\n0,0,0,2,0,x\n1,0,0,100,0,x\n2,0,0,100,0,x\n3,0,0,100,0,x\n4,0,0,100,0,x\n5,0,0,100,0,x";
        Check.False(LoadoutProtocol.TryDecode(Raw(chain), out _));
        Check.True(LoadoutProtocol.TryParse(["9", Raw(chain)], out int ticket, out _) is false && ticket == 9, "the refusal keeps its ticket");
    }

    private static string Raw(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    [Test]
    public static void Payload_RefusesMalformedInput()
    {
        Check.False(LoadoutProtocol.TryDecode("not base64!", out _));
        Check.False(LoadoutProtocol.TryDecode("", out _));
        Check.False(LoadoutProtocol.TryDecode(Raw("2\n0,0,0,1,0,x"), out _), "another format version");
        Check.False(LoadoutProtocol.TryDecode(Raw("1\n1,0,0,1,0,x"), out _), "a child without a parent");
        Check.False(LoadoutProtocol.TryDecode(Raw("1\n0,0,0,1,0,x\n2,0,0,1,0,y"), out _), "skips a level");
        Check.False(LoadoutProtocol.TryDecode(Raw("1\n0,-1,0,1,0,x"), out _));
        Check.False(LoadoutProtocol.TryDecode(Raw("1\n0,0,0,101,0,x"), out _));
        Check.False(LoadoutProtocol.TryDecode(Raw("1\n0,0,0,1,0"), out _));
        Check.True(LoadoutProtocol.TryDecode(Raw("1\n0,0,0,1,0,a\n1,0,0,1,0,b\n0,1,0,1,0,c"), out List<LoadoutItem> items));
        Check.Equal("a@0.0x1q0[b@0.0x1q0[]];c@0.1x1q0[]", Describe(items), "a shallower line closes the open parents");
        Check.False(LoadoutProtocol.TryParse(["x", "MQ=="], out _, out _), "the ticket is a number");
        Check.False(LoadoutProtocol.TryParse(["1"], out _, out _));
    }

    [Test]
    public static void Reply_RoundTrips()
    {
        foreach (LoadoutReply reply in new LoadoutReply[]
        {
            new(3, LoadoutOutcome.Done, 20, 1, 2),
            new(4, LoadoutOutcome.NoCharacter),
            new(5, LoadoutOutcome.Invalid),
            new(6, LoadoutOutcome.Busy),
        })
        {
            Check.True(LoadoutProtocol.TryParseReply(LoadoutProtocol.Format(reply), out LoadoutReply back));
            Check.Equal(reply, back);
        }
        Check.False(LoadoutProtocol.TryParseReply("[F3] 3 delivered 1 1 x", out _), "the catalogue's answers are not the loadouts'");
        Check.False(LoadoutProtocol.TryParseReply("[F3L] 3 done 1", out _));
    }

    [Test]
    public static void File_RoundTripsAndNormalizes()
    {
        var book = new LoadoutBook { Loadouts = [new() { Name = "  Assalto  ", Saved = new DateTime(2026, 12, 15, 20, 0, 0, DateTimeKind.Utc), Items = Kit() }] };
        Check.True(LoadoutCodec.TryRead(LoadoutCodec.Write(book), out LoadoutBook back, out _));
        Check.Equal("Assalto", back.Loadouts[0].Name);
        Check.Equal(Describe(Kit()), Describe(back.Loadouts[0].Items));
        Check.Equal("Head", back.Loadouts[0].Items[1].Worn);
        Check.Equal(book.Loadouts[0].Saved, back.Loadouts[0].Saved);

        string json = """{ "loadouts": [ { "name": "", "items": [ { "id": "", "count": 5 }, { "id": "x", "count": 999, "quality": -3, "worn": null } ] }, null ] }""";
        Check.True(LoadoutCodec.TryRead(json, out LoadoutBook odd, out _));
        Check.Equal(1, odd.Loadouts.Count);
        Check.Equal("Loadout 1", odd.Loadouts[0].Name);
        Check.Equal("x@0.0x100q0[]", Describe(odd.Loadouts[0].Items));
        Check.Equal("Any", odd.Loadouts[0].Items[0].Worn);
        Check.False(LoadoutCodec.TryRead("{ broken", out LoadoutBook empty, out string? error));
        Check.Equal(0, empty.Loadouts.Count);
        Check.True(error is not null);
    }

    [Test]
    public static void Name_IsTrimmedAndBounded()
    {
        Check.Equal("Kit", LoadoutBook.CleanName(" Kit\t\n", 1));
        Check.Equal("Loadout 3", LoadoutBook.CleanName("   ", 3));
        Check.Equal(LoadoutBook.MaxNameLength, LoadoutBook.CleanName(new string('a', 80), 1).Length);
    }
}
