namespace tPoseidon.Core.LibConfig;

public static class ShopOverrideMerge
{
    public static IReadOnlyList<ShopZoneEntry> Shops(IEnumerable<ShopZoneEntry> baseRows, ShopOverrides overrides)
    {
        ArgumentNullException.ThrowIfNull(baseRows);
        ArgumentNullException.ThrowIfNull(overrides);
        var rows = baseRows.ToList();
        foreach (var change in overrides.Shops)
        {
            var index = rows.FindIndex(row => row.MapName == change.MapName && row.NpcType == change.NpcType && row.PosId == change.PosId);
            if (change.Remove)
            {
                if (index >= 0) rows.RemoveAt(index);
                continue;
            }
            var current = index >= 0
                ? rows[index]
                : new ShopZoneEntry { MapName = change.MapName, NpcType = change.NpcType, PosId = change.PosId };
            var merged = current with
            {
                PurchaseRate = change.PurchaseRate ?? current.PurchaseRate,
                SellingRate = change.SellingRate ?? current.SellingRate,
                ItemTable = change.ItemTable ?? current.ItemTable,
                Script = change.Script ?? current.Script,
            };
            if (index >= 0) rows[index] = merged;
            else rows.Add(merged);
        }
        return rows;
    }

    public static IReadOnlyList<SkillShopZoneEntry> SkillShops(IEnumerable<SkillShopZoneEntry> baseRows, ShopOverrides overrides)
    {
        ArgumentNullException.ThrowIfNull(baseRows);
        ArgumentNullException.ThrowIfNull(overrides);
        var rows = baseRows.ToList();
        foreach (var change in overrides.SkillShops)
        {
            var index = rows.FindIndex(row => row.MapName == change.MapName && row.NpcType == change.NpcType && row.PosId == change.PosId);
            if (change.Remove)
            {
                if (index >= 0) rows.RemoveAt(index);
                continue;
            }
            var current = index >= 0
                ? rows[index]
                : new SkillShopZoneEntry { MapName = change.MapName, NpcType = change.NpcType, PosId = change.PosId };
            var merged = current with
            {
                JobQuestId = change.JobQuestId ?? current.JobQuestId,
                LimitJobType = change.LimitJobType ?? current.LimitJobType,
                ChangeType = change.ChangeType ?? current.ChangeType,
                ChangeJob = change.ChangeJob ?? current.ChangeJob,
                PurchaseRate = change.PurchaseRate ?? current.PurchaseRate,
                SellingRate = change.SellingRate ?? current.SellingRate,
                ItemTable = change.ItemTable ?? current.ItemTable,
                LimitSkillMaster = change.LimitSkillMaster ?? current.LimitSkillMaster,
                Pages = change.Pages is { } pages ? pages.Select(page => (page.Kind, page.Text)).ToArray() : current.Pages,
            };
            if (index >= 0) rows[index] = merged;
            else rows.Add(merged);
        }
        return rows;
    }

    public static IReadOnlyDictionary<string, IReadOnlyList<ShopGoodsEntry>> Goods(
        IReadOnlyDictionary<string, IReadOnlyList<ShopGoodsEntry>> baseTables, ShopOverrides overrides)
    {
        ArgumentNullException.ThrowIfNull(baseTables);
        ArgumentNullException.ThrowIfNull(overrides);
        var tables = baseTables.ToDictionary(pair => pair.Key, pair => pair.Value.ToList(), StringComparer.Ordinal);
        foreach (var change in overrides.Goods)
        {
            if (change.Table.Length == 0) continue;
            if (!tables.TryGetValue(change.Table, out var rows))
            {
                if (change.Remove) continue;
                tables[change.Table] = rows = new List<ShopGoodsEntry>();
            }
            var index = rows.FindIndex(row => row.ItemId == change.ItemId);
            if (change.Remove)
            {
                if (index >= 0) rows.RemoveAt(index);
                continue;
            }
            var current = index >= 0 ? rows[index] : new ShopGoodsEntry { Table = change.Table, ItemId = change.ItemId };
            var merged = current with
            {
                PurchaseRate = change.PurchaseRate ?? current.PurchaseRate,
                SellingRate = change.SellingRate ?? current.SellingRate,
                OutOfStock = change.OutOfStock ?? current.OutOfStock,
            };
            if (index >= 0) rows[index] = merged;
            else rows.Add(merged);
        }
        foreach (var order in overrides.GoodsOrder)
        {
            if (order.Table.Length == 0 || !tables.TryGetValue(order.Table, out var listed)) continue;
            tables[order.Table] = Arranged(listed, order.ItemIds);
        }
        return tables.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<ShopGoodsEntry>)pair.Value, StringComparer.Ordinal);
    }

    private static List<ShopGoodsEntry> Arranged(List<ShopGoodsEntry> rows, IEnumerable<int> order)
    {
        var remaining = new List<ShopGoodsEntry>(rows);
        var arranged = new List<ShopGoodsEntry>(rows.Count);
        foreach (var itemId in order)
        {
            var index = remaining.FindIndex(row => row.ItemId == itemId);
            if (index < 0) continue;
            arranged.Add(remaining[index]);
            remaining.RemoveAt(index);
        }
        arranged.AddRange(remaining);
        return arranged;
    }

    public static IReadOnlyDictionary<int, float> PriceRates(IReadOnlyDictionary<int, float> baseRates, ShopOverrides overrides)
    {
        ArgumentNullException.ThrowIfNull(baseRates);
        ArgumentNullException.ThrowIfNull(overrides);
        var rates = new Dictionary<int, float>(baseRates);
        foreach (var change in overrides.PriceRates)
        {
            if (change.Remove) rates.Remove(change.MapId);
            else rates[change.MapId] = change.Rate;
        }
        return rates;
    }

    public static IReadOnlySet<string> GoodsTablesOf(IEnumerable<ShopZoneEntry> shops, IEnumerable<SkillShopZoneEntry> skillShops) =>
        shops.Select(row => row.ItemTable).Concat(skillShops.Select(row => row.ItemTable)).Where(table => table.Length > 0).ToHashSet(StringComparer.Ordinal);
}
