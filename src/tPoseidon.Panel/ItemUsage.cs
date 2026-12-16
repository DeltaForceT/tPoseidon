using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public enum ItemUsageKind
{
    MonsterDrop,
    Shop,
    QuestReward,
    QuestNeed,
    Box,
    Recipe,
    Set,
    Pet,
    MyShop,
    SkillMaster,
}

public sealed record ItemUsage(ItemUsageKind Kind, string Where, string Detail)
{
    public int MonsterId { get; init; }

    public string RecipeTable { get; init; } = string.Empty;

    public int RecipeId { get; init; }

    public string Section { get; init; } = string.Empty;

    public string SectionTable { get; init; } = string.Empty;

    public int SectionId { get; init; }
    public ShopSale? Seller { get; init; }

    public int MyShopCode { get; init; }
    public int BoxId { get; init; }

    public int LevelGiftId { get; init; }

    public int SkillId { get; init; }
}

public sealed record ItemUsageSources(
    IReadOnlyList<MonsterParamEntry> Monsters,
    IReadOnlyList<MonItemDropInfoEntry> DropRows,
    IReadOnlyList<MonItemTableDropEntry> DropTables,
    IReadOnlyList<ShopZoneEntry> ShopZones,
    IReadOnlyList<ShopGoodsEntry> ShopGoods,
    IReadOnlyList<QuestInfoEntry> Quests,
    IReadOnlyList<QuestResultEntry> QuestResults,
    BoxTables Boxes,
    Func<int, string> NpcName,
    Func<int, string> ItemName);

public sealed class ItemUsageIndex
{
    public const int PerKind = 40;

    private readonly Dictionary<int, List<ItemUsage>> _byItem = [];

    private ItemUsageIndex()
    {
    }

    public static ItemUsageIndex Empty { get; } = new();

    public int ItemCount => _byItem.Count;

    public static ItemUsageIndex Build(ItemUsageSources sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var index = new ItemUsageIndex();
        index.AddDrops(sources);
        index.AddShops(sources);
        index.AddQuests(sources);
        index.AddBoxes(sources);
        return index;
    }

    public IReadOnlyList<ItemUsage> Of(int item) => _byItem.TryGetValue(item, out var list) ? list : [];

    private void Add(int item, ItemUsageKind kind, string where, string detail, int monsterId = 0)
    {
        if (item <= 0)
        {
            return;
        }

        if (!_byItem.TryGetValue(item, out var list))
        {
            list = [];
            _byItem[item] = list;
        }

        if (!list.Any(entry => entry.Kind == kind && entry.Where == where && entry.Detail == detail && entry.MonsterId == monsterId))
        {
            list.Add(new ItemUsage(kind, where, detail) { MonsterId = monsterId });
        }
    }

    private void AddDrops(ItemUsageSources sources)
    {
        var tables = sources.DropTables.GroupBy(table => table.Id).ToDictionary(group => group.Key, group => group.First());
        var rows = sources.DropRows.GroupBy(row => row.Id).ToDictionary(group => group.Key, group => group.First());
        var perRow = new Dictionary<int, List<MonsterParamEntry>>();
        foreach (var monster in sources.Monsters.Where(monster => monster.ItemDropIdx != 0 && !string.IsNullOrWhiteSpace(monster.Name)))
        {
            if (!perRow.TryGetValue(monster.ItemDropIdx, out var list))
            {
                list = [];
                perRow[monster.ItemDropIdx] = list;
            }

            list.Add(monster);
        }

        foreach (var (rowId, monsters) in perRow)
        {
            if (!rows.TryGetValue(rowId, out var row))
            {
                continue;
            }

            var found = new List<(int Item, float Rate)>();
            found.AddRange(row.Items.Select(item => (item.ItemId, item.Rate)));
            foreach (var sub in row.SubTables)
            {
                if (tables.TryGetValue(sub.TableId, out var table))
                {
                    found.AddRange(table.Slots.Select(slot => (slot.ItemId, sub.Rate)));
                }
            }

            foreach (var (item, rate) in found)
            {
                var added = 0;
                foreach (var monster in monsters.OrderBy(monster => monster.Level))
                {
                    if (added++ >= PerKind)
                    {
                        break;
                    }

                    Add(item, ItemUsageKind.MonsterDrop, monster.Name.Trim(), $"Lv {monster.Level}, {rate:0.####}", monster.Id);
                }
            }
        }
    }

    private void AddShops(ItemUsageSources sources)
    {
        var sellers = sources.ShopZones.Where(zone => zone.ItemTable.Length > 0).GroupBy(zone => zone.ItemTable, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
        foreach (var good in sources.ShopGoods)
        {
            if (!sellers.TryGetValue(good.Table, out var zones))
            {
                Add(good.ItemId, ItemUsageKind.Shop, good.Table, string.Empty);
                continue;
            }

            foreach (var zone in zones.Take(PerKind))
            {
                Add(good.ItemId, ItemUsageKind.Shop, sources.NpcName(zone.NpcType), zone.MapName);
            }
        }
    }

    private void AddQuests(ItemUsageSources sources)
    {
        var names = sources.Quests.GroupBy(quest => quest.Id).ToDictionary(group => group.Key, group => group.First().Name.Trim());
        foreach (var result in sources.QuestResults)
        {
            var name = names.TryGetValue(result.QuestId, out var found) ? found : "#" + result.QuestId;
            foreach (var (item, count) in result.NonEmptyItems())
            {
                Add(item, ItemUsageKind.QuestReward, name, "x" + count);
            }
        }

        foreach (var quest in sources.Quests)
        {
            var needs = new[] { (quest.SrcItem0, quest.Cnt0), (quest.SrcItem1, quest.Cnt1), (quest.SrcItem2, quest.Cnt2), (quest.SrcItem3, quest.Cnt3), (quest.SrcItem4, quest.Cnt4), (quest.SrcItem5, quest.Cnt5) };
            foreach (var (item, count) in needs.Where(need => need.Item1 > 0))
            {
                Add(item, ItemUsageKind.QuestNeed, quest.Name.Trim(), "x" + count);
            }
        }
    }

    private void AddBoxes(ItemUsageSources sources)
    {
        foreach (var box in sources.Boxes.Keyboxes.Values)
        {
            var label = sources.ItemName(box.BoxItemId);
            Add(box.NormalItemId, ItemUsageKind.Box, label, "normal");
            Add(box.RareItemIdA, ItemUsageKind.Box, label, "rare");
            Add(box.RareItemIdB, ItemUsageKind.Box, label, "rare");
            foreach (var key in box.KeyItemIds)
            {
                Add(key, ItemUsageKind.Box, label, "key");
            }
        }

        foreach (var bonus in sources.Boxes.Bonuses.Values)
        {
            var label = sources.ItemName(bonus.PresentId);
            Add(bonus.SelectItemId, ItemUsageKind.Box, label, "bonus");
        }
    }
}
