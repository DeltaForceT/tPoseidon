using tPoseidon.Core.Common;

namespace tPoseidon.Hosting.Events;

public sealed record EventFacts(Func<int, bool> HasQuest, Func<string, bool> HasTalk, Func<int, bool> HasItem, Func<int, bool> HasMonster, Func<int, bool> HasMap, Func<int, string, bool> HasLook);

public static class ReadyEvents
{
    public const string Halloween = "halloween";
    public const string Christmas = "christmas";
    public const string NewYear = "new-year";
    public const string Valentine = "valentine";

    private const int Megalopolis = 1;
    private const int Relics = 8;
    private const int Swamp = 11;
    private const int Beach = 12;
    private const int SoutheastForest = 16;
    private const int DesertBeachPath = 17;
    private const int NorthwestPath = 18;
    private const int Seabed = 27;
    private const int DeepSwamp = 49;
    private const int Ceremonia = 86;
    private const int FirstRoseField = 89;
    private const int SecondRoseField = 90;
    private const int DeepSnow = 98;
    private const int SleetForest = 146;
    private const int ChristmasGarden = 319;
    private const int MegaloLand = 545;
    private const int PumpkinGarden = 546;

    private static readonly int[] Park = [MegaloLand, PumpkinGarden];
    private static readonly int[] TownPaths = [SoutheastForest, DesertBeachPath, NorthwestPath];
    private static readonly int[] LonelySnowmen = [2153, 2154, 2155];
    private static readonly int[] SnowmenInLove = [2156, 2157, 2034];
    private static readonly int[] Grudges = [2153, 2154, 2155, 2156, 2157];

    public static IReadOnlyList<string> Kinds { get; } = [Halloween, Christmas, NewYear, Valentine];

    public static ServerEvent? Make(string kind, EventFacts facts, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var whole = kind switch
        {
            Halloween => HalloweenEvent(),
            Christmas => ChristmasEvent(),
            NewYear => NewYearEvent(),
            Valentine => ValentineEvent(),
            _ => null,
        };
        if (whole is null) return null;
        var usable = whole with
        {
            Id = Guid.NewGuid().ToString("N"),
            Kind = kind,
            EveryYear = true,
            People = whole.People.Where(person => facts.HasMap(person.Map) && facts.HasTalk(person.Talk) && person.Quests.All(facts.HasQuest)).Select(person => person with { AfterQuests = person.AfterQuests.Where(facts.HasQuest).ToList() }).ToList(),
            Drops = whole.Drops.Where(rule => facts.HasItem(rule.Item) && rule.Maps.All(facts.HasMap) && (rule.Monster == 0 || facts.HasMonster(rule.Monster))).ToList(),
            Monsters = whole.Monsters.Where(monster => facts.HasMap(monster.Map) && facts.HasMonster(monster.Monster)).ToList(),
            Looks = whole.Looks.Where(look => facts.HasLook(look.Map, look.File)).ToList(),
        };
        return usable.People.Count == 0 && usable.Looks.Count == 0 ? null : OnNextDates(usable, now);
    }

    private static ServerEvent OnNextDates(ServerEvent item, DateTime now)
    {
        var (from, until) = (item.From!.Value, item.Until!.Value);
        var years = now.Year - from.Year;
        if (until.AddYears(years - 1) > now) years--;
        else if (until.AddYears(years) <= now) years++;
        return item with { From = from.AddYears(years), Until = until.AddYears(years) };
    }

    private static ServerEvent HalloweenEvent() => new()
    {
        From = new DateTime(2025, 10, 18, 6, 0, 0),
        Until = new DateTime(2025, 11, 2, 6, 0, 0),
        Looks = [new EventLook(Megalopolis, "map_sq00_event02")],
        People =
        [
            Person(Megalopolis, 50, 1197, "NpcMsg_2012_HWEvent_Npc198_A", [2826]) with { Teleport = 171, Exchange = "Exchange_Event_HW_Head" },
            Person(MegaloLand, 7, 1341, "NpcMsg_2012_HWEvent_Npc342", [2827]),
            Person(MegaloLand, 8, 1191, "NpcMsg_2012_HWEvent_Npc192", [2828]),
            Person(MegaloLand, 3, 1192, "NpcMsg_2012_HWEvent_Npc193", [2829]),
            Person(MegaloLand, 4, 1362, "NpcMsg_2012_HWEvent_Npc363", [2830], [2827]),
            Person(MegaloLand, 5, 1059, "NpcMsg_10Event_npc60", [2554, 2555]),
            Person(MegaloLand, 6, 1001, "NpcMsg_10Event_npc2", [2556, 2557], [2554, 2555]),
            Person(MegaloLand, 2, 1112, "NpcMsg_10Event_npc113", [2558], [2556]),
            Person(MegaloLand, 1, 1290, "NpcMsg_10Event_npc291", []) with { Exchange = "Exchange_Shop_Square_3" },
            Person(PumpkinGarden, 1, 1197, "NpcMsg_10Event_npc198", [], [2554]) with { Exchange = "Exchange_Event_HW_Outfit" },
        ],
        Monsters =
        [
            new EventMonster(MegaloLand, 2087, 20),
            new EventMonster(MegaloLand, 2139, 12),
            new EventMonster(MegaloLand, 2372, 8),
            new EventMonster(PumpkinGarden, 2095, 20),
            new EventMonster(PumpkinGarden, 2161, 25),
        ],
        Drops =
        [
            Dig(432797, 12),
            Dig(66147, 12, Park),
            Dig(66148, 12, Park),
            Dig(65582, 10, MegaloLand),
            Dig(65578, 8, Park),
            Dig(65579, 8, Park),
            Dig(65580, 8, Park),
            Kill(65578, 8, Park),
            Kill(65579, 8, Park),
            Kill(65580, 8, Park),
            Kill(66149, 12, Park),
            Kill(66150, 12, Park),
            Kill(66146, 12, Park),
            Kill(64366, 15, PumpkinGarden),
        ],
    };

    private static ServerEvent ChristmasEvent() => new()
    {
        From = new DateTime(2025, 12, 14, 6, 0, 0),
        Until = new DateTime(2026, 1, 2, 6, 0, 0),
        Looks = [new EventLook(Megalopolis, "map_sq00_event01")],
        People =
        [
            Person(Megalopolis, 50, 1294, "NpcMsg_Npc295_CM2012", [2847]) with { Teleport = 172, Exchange = "Exchange_Event" },
            Person(Megalopolis, 19, 1124, "NpcMsg_Npc125_CM2012", [2851]) with { Teleport = 172, Exchange = "Exchange_Event4" },
            Person(ChristmasGarden, 8, 1185, "NpcMsg_Npc186_CM2012", [2848], [2847]),
            Person(ChristmasGarden, 7, 1004, "NpcMsg_Npc5_CM2012", [2849], [2847]),
            Person(ChristmasGarden, 0, 1054, "NpcMsg_Npc55_CM2012", [2850], [2847]),
            Person(ChristmasGarden, 3, 1049, "NpcMsg_Npc50_CM2012", [21013], [2847]),
            Person(ChristmasGarden, 6, 1069, "NpcMsg_Npc70_CM2012", [2852], [2851]),
            Person(ChristmasGarden, 5, 1078, "NpcMsg_Npc79_CM2012", [2853], [2851]),
            Person(ChristmasGarden, 4, 1264, "NpcMsg_Npc265_CM2012", [2854], [2851]),
            Person(ChristmasGarden, 2, 1050, "NpcMsg_Npc51_CM2012", [21014], [2851]),
        ],
        Monsters =
        [
            new EventMonster(ChristmasGarden, 2153, 20),
            new EventMonster(ChristmasGarden, 2154, 12),
            new EventMonster(ChristmasGarden, 2155, 8),
            new EventMonster(ChristmasGarden, 2156, 15),
            new EventMonster(ChristmasGarden, 2157, 10),
            new EventMonster(ChristmasGarden, 2034, 6),
        ],
        Drops =
        [
            Dig(66243, 22, ChristmasGarden),
            Dig(66245, 22, ChristmasGarden),
            Dig(66252, 22, ChristmasGarden),
            Dig(66254, 22, ChristmasGarden),
            .. LonelySnowmen.Select(snowman => Kill(66244, 50, ChristmasGarden) with { Monster = snowman }),
            .. SnowmenInLove.Select(snowman => Kill(66253, 50, ChristmasGarden) with { Monster = snowman }),
        ],
    };

    private static ServerEvent NewYearEvent() => new()
    {
        From = new DateTime(2025, 12, 30, 6, 0, 0),
        Until = new DateTime(2026, 1, 8, 6, 0, 0),
        People =
        [
            Person(Megalopolis, 17, 1172, "NpcMsg_2012NYEvent_Npc173", [2726]),
            Person(Ceremonia, 80, 1050, "NpcMsg_2012NYEvent_Npc51", [2727], [2726]),
            Person(Ceremonia, 28, 1032, "NpcMsg_2012NYEvent_Npc33", [2728], [2726]),
            Person(Ceremonia, 26, 1131, "NpcMsg_2012NYEvent_Npc132", [2729], [2726]),
            Person(Ceremonia, 27, 1311, "NpcMsg_2012NYEvent_Npc312", [21001], [2726]) with { Exchange = "Exchange_Shop_2012NYEvent" },
        ],
        Monsters = [new EventMonster(SoutheastForest, 2030, 40), new EventMonster(DesertBeachPath, 2031, 40), new EventMonster(NorthwestPath, 2032, 40)],
        Drops = [Dig(65971, 6), Kill(65972, 15, TownPaths), Kill(65973, 5), Kill(65980, 3, SoutheastForest)],
    };

    private static ServerEvent ValentineEvent() => new()
    {
        From = new DateTime(2026, 2, 7, 6, 0, 0),
        Until = new DateTime(2026, 2, 16, 6, 0, 0),
        People =
        [
            Person(Megalopolis, 50, 1038, "NpcMsg_09Valentine_Npc39", [2336]),
            Person(Megalopolis, 19, 1187, "NpcMsg_09Valentine_Npc188", [214, 2340]),
            Person(Megalopolis, 17, 1190, "NpcMsg_09Valentine_Npc191_1", [2342, 2343]),
            Person(Megalopolis, 4, 1198, "NpcMsg_09Valentine_Npc199", [2344]),
            Person(Ceremonia, 26, 1190, "NpcMsg_09Valentine_Npc191", [2337, 2338]),
            Person(Ceremonia, 27, 1093, "NpcMsg_09Valentine_Npc94", [2339]) with { Compounder = "Compounder_Event_Valentine" },
            Person(Ceremonia, 28, 1108, "NpcMsg_09Valentine_Npc109", [2341]),
            Person(Ceremonia, 20, 1067, "NpcMsg_09Valentine_Npc68", []) with { Exchange = "Exchange_Event_Valentine" },
        ],
        Monsters =
        [
            new EventMonster(Beach, 2153, 20),
            new EventMonster(DesertBeachPath, 2153, 20),
            new EventMonster(Relics, 2154, 20),
            new EventMonster(Seabed, 2154, 20),
            new EventMonster(FirstRoseField, 2155, 20),
            new EventMonster(SecondRoseField, 2155, 20),
            new EventMonster(Swamp, 2156, 20),
            new EventMonster(DeepSwamp, 2156, 20),
            new EventMonster(DeepSnow, 2157, 20),
            new EventMonster(SleetForest, 2157, 20),
        ],
        Drops =
        [
            Dig(65101, 8, SoutheastForest, DesertBeachPath),
            Kill(65100, 8, SoutheastForest, DesertBeachPath),
            .. Grudges.Select(grudge => Kill(65103, 35) with { Monster = grudge }),
            .. Grudges.Select(grudge => Kill(65104, 35) with { Monster = grudge }),
        ],
    };

    private static EventPerson Person(int map, int point, int type, string talk, IReadOnlyList<int> quests, IReadOnlyList<int>? after = null) =>
        new() { Map = map, Point = point, Type = type, Talk = talk, Quests = quests, AfterQuests = after ?? [] };

    private static ZoneDropRule Dig(int item, double chance, params int[] maps) => new() { Source = ZoneDropSource.Drilling, Item = item, Chance = chance, Maps = maps };

    private static ZoneDropRule Kill(int item, double chance, params int[] maps) => new() { Source = ZoneDropSource.Monsters, Item = item, Chance = chance, Maps = maps };
}
