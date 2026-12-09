using System.Globalization;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Hosting.Shops;

public enum SellerKind
{
    Shop,
    SkillShop,
}

public sealed record SellerView(
    SellerKind Kind,
    string MapName,
    int NpcType,
    int PosId,
    string ItemTable,
    float PurchaseRate,
    float SellingRate,
    string Script,
    bool HasMapPoint,
    bool Added,
    bool Edited);

public sealed record GoodsView(
    string Table,
    int ItemId,
    string ItemName,
    float PurchaseRate,
    float SellingRate,
    bool OutOfStock,
    bool Added,
    bool Edited);

public sealed record NewSellerCheck(bool Allowed, string Reason, IReadOnlyList<ushort> FreePoints);

public sealed class ShopsEditor
{
    private readonly ShopsSource _source;
    private readonly Dictionary<string, IReadOnlyList<ShopGoodsEntry>> _baseGoods = new(StringComparer.Ordinal);
    private ShopOverrides _overrides;

    public ShopsEditor(ShopsSource source, ShopOverrides overrides)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _overrides = overrides ?? throw new ArgumentNullException(nameof(overrides));
    }

    public ShopOverrides Overrides => _overrides;

    public ShopsSource Source => _source;

    public bool IsEmpty => _overrides.IsEmpty;

    public void Replace(ShopOverrides overrides) => _overrides = overrides ?? throw new ArgumentNullException(nameof(overrides));

    public void Save(string path) => _overrides.Save(path);

    public float PriceRate(ShopMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var change = _overrides.PriceRates.LastOrDefault(rate => rate.MapId == map.Id && !rate.Remove);
        return change?.Rate ?? map.BaseRate;
    }

    public bool PriceRateEdited(ShopMap map) => _overrides.PriceRates.Any(rate => rate.MapId == map.Id);

    public void SetPriceRate(ShopMap map, float rate)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (rate < 0f || float.IsNaN(rate) || float.IsInfinity(rate)) throw new HostingException("The price rate must be 0 or more. A rate of 0 means the default of 1.");
        _overrides.PriceRates.RemoveAll(entry => entry.MapId == map.Id);
        if (rate != map.BaseRate) _overrides.PriceRates.Add(new ShopPriceRateOverride { MapId = map.Id, Rate = rate });
    }

    public IReadOnlyList<SellerView> Sellers(ShopMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var views = new List<SellerView>();
        var shopName = TableSuffix(map.ShopTable, "Shop_");
        if (shopName is not null)
        {
            foreach (var row in ShopOverrideMerge.Shops(_source.Shops, _overrides).Where(row => row.MapName == shopName))
            {
                var original = _source.Shops.FirstOrDefault(candidate => SameKey(candidate.MapName, candidate.NpcType, candidate.PosId, row.MapName, row.NpcType, row.PosId));
                views.Add(new SellerView(SellerKind.Shop, row.MapName, row.NpcType, row.PosId, row.ItemTable, row.PurchaseRate, row.SellingRate, row.Script,
                    _source.HasPoint(map.Id, (ushort)row.PosId, MapPointTypes.Shop), original is null, original is not null && original != row));
            }
        }

        var skillName = TableSuffix(map.SkillShopTable, "SkillShopTalk_");
        if (skillName is not null)
        {
            foreach (var row in ShopOverrideMerge.SkillShops(_source.SkillShops, _overrides).Where(row => row.MapName == skillName))
            {
                var original = _source.SkillShops.FirstOrDefault(candidate => SameKey(candidate.MapName, candidate.NpcType, candidate.PosId, row.MapName, row.NpcType, row.PosId));
                views.Add(new SellerView(SellerKind.SkillShop, row.MapName, row.NpcType, row.PosId, row.ItemTable, row.PurchaseRate, row.SellingRate, string.Empty,
                    _source.HasPoint(map.Id, (ushort)row.PosId, MapPointTypes.SkillShop), original is null, original is not null && original != row));
            }
        }

        return views;
    }

    public IReadOnlyList<GoodsView> Goods(string itemTable)
    {
        ArgumentNullException.ThrowIfNull(itemTable);
        var baseRows = BaseGoods(itemTable);
        var merged = ShopOverrideMerge.Goods(new Dictionary<string, IReadOnlyList<ShopGoodsEntry>>(StringComparer.Ordinal) { [itemTable] = baseRows }, _overrides);
        if (!merged.TryGetValue(itemTable, out var rows)) return Array.Empty<GoodsView>();
        return rows.Select(row =>
        {
            var original = baseRows.FirstOrDefault(candidate => candidate.ItemId == row.ItemId);
            return new GoodsView(itemTable, row.ItemId, NameOf(row.ItemId), row.PurchaseRate, row.SellingRate, row.OutOfStock, original is null, original is not null && original != row);
        }).ToList();
    }

    public string NameOf(int itemId) => _source.Catalog.Items.Find(itemId)?.Name ?? "item " + itemId.ToString(CultureInfo.InvariantCulture);

    public void SetGoods(string itemTable, int itemId, float purchaseRate, float sellingRate, bool outOfStock)
    {
        ArgumentException.ThrowIfNullOrEmpty(itemTable);
        if (itemId <= 0) throw new HostingException("Pick an item first.");
        if (purchaseRate < 0f || sellingRate < 0f) throw new HostingException("Rates cannot be negative. A rate of 0 means the seller's own rate.");
        _overrides.Goods.RemoveAll(entry => entry.Table == itemTable && entry.ItemId == itemId);
        var original = BaseGoods(itemTable).FirstOrDefault(candidate => candidate.ItemId == itemId);
        if (original is not null && original.PurchaseRate == purchaseRate && original.SellingRate == sellingRate && original.OutOfStock == outOfStock) return;
        _overrides.Goods.Add(new ShopGoodsOverride { Table = itemTable, ItemId = itemId, PurchaseRate = purchaseRate, SellingRate = sellingRate, OutOfStock = outOfStock });
    }

    public void RemoveGoods(string itemTable, int itemId)
    {
        ArgumentException.ThrowIfNullOrEmpty(itemTable);
        _overrides.Goods.RemoveAll(entry => entry.Table == itemTable && entry.ItemId == itemId);
        if (BaseGoods(itemTable).Any(candidate => candidate.ItemId == itemId))
        {
            _overrides.Goods.Add(new ShopGoodsOverride { Table = itemTable, ItemId = itemId, Remove = true });
        }
    }

    public void RestoreGoods(string itemTable, int itemId) =>
        _overrides.Goods.RemoveAll(entry => entry.Table == itemTable && entry.ItemId == itemId);

    public bool GoodsOrderEdited(string itemTable) => _overrides.GoodsOrder.Any(entry => entry.Table == itemTable);

    public void MoveGoods(string itemTable, int itemId, int toIndex)
    {
        ArgumentException.ThrowIfNullOrEmpty(itemTable);
        var ids = Goods(itemTable).Select(row => row.ItemId).ToList();
        var from = ids.IndexOf(itemId);
        if (from < 0) throw new HostingException($"The item {itemId} is not in the goods of {itemTable}.");
        ids.RemoveAt(from);
        ids.Insert(Math.Clamp(toIndex, 0, ids.Count), itemId);
        SetGoodsOrder(itemTable, ids);
    }

    public void SwapGoods(string itemTable, int itemId, int otherItemId)
    {
        ArgumentException.ThrowIfNullOrEmpty(itemTable);
        var ids = Goods(itemTable).Select(row => row.ItemId).ToList();
        var first = ids.IndexOf(itemId);
        var second = ids.IndexOf(otherItemId);
        if (first < 0 || second < 0) throw new HostingException($"Both items must be in the goods of {itemTable}.");
        (ids[first], ids[second]) = (ids[second], ids[first]);
        SetGoodsOrder(itemTable, ids);
    }

    public void ResetGoodsOrder(string itemTable)
    {
        ArgumentException.ThrowIfNullOrEmpty(itemTable);
        _overrides.GoodsOrder.RemoveAll(entry => entry.Table == itemTable);
    }

    private void SetGoodsOrder(string itemTable, IReadOnlyList<int> ids)
    {
        _overrides.GoodsOrder.RemoveAll(entry => entry.Table == itemTable);
        var natural = ShopOverrideMerge.Goods(new Dictionary<string, IReadOnlyList<ShopGoodsEntry>>(StringComparer.Ordinal) { [itemTable] = BaseGoods(itemTable) }, _overrides);
        var naturalIds = natural.TryGetValue(itemTable, out var rows) ? rows.Select(row => row.ItemId).ToList() : new List<int>();
        if (naturalIds.SequenceEqual(ids)) return;
        var order = new ShopGoodsOrderOverride { Table = itemTable };
        order.ItemIds.AddRange(ids);
        _overrides.GoodsOrder.Add(order);
    }

    public NewSellerCheck CheckNewSeller(ShopMap map, SellerKind kind)
    {
        ArgumentNullException.ThrowIfNull(map);
        var table = kind == SellerKind.Shop ? map.ShopTable : map.SkillShopTable;
        var prefix = kind == SellerKind.Shop ? "Shop_" : "SkillShopTalk_";
        var label = kind == SellerKind.Shop ? "shop" : "skill shop";
        var type = kind == SellerKind.Shop ? MapPointTypes.Shop : MapPointTypes.SkillShop;
        if (TableSuffix(table, prefix) is null)
        {
            return new NewSellerCheck(false, $"{map.Name} has no {label} table, so a new {label} seller cannot be added there.", Array.Empty<ushort>());
        }

        var used = Sellers(map).Where(seller => seller.Kind == kind).Select(seller => (ushort)seller.PosId).ToHashSet();
        var free = _source.PointIds(map.Id, type).Where(id => !used.Contains(id)).ToList();
        return free.Count == 0
            ? new NewSellerCheck(false, $"The map file of {map.Name} has no free {label} point left, so a new {label} seller cannot be placed there. The client only shows a seller at a point stored in its own map file. Sellers that already exist can still be edited.", free)
            : new NewSellerCheck(true, string.Empty, free);
    }

    public void AddSeller(ShopMap map, SellerKind kind, int npcType, int posId, string itemTable, float purchaseRate, float sellingRate, string script)
    {
        ArgumentNullException.ThrowIfNull(map);
        var check = CheckNewSeller(map, kind);
        if (!check.Allowed) throw new HostingException(check.Reason);
        if (!check.FreePoints.Contains((ushort)posId))
        {
            throw new HostingException($"Point {posId} is not a free point of {map.Name}. Free points: {string.Join(", ", check.FreePoints)}.");
        }

        if (npcType <= 0) throw new HostingException("Give the seller a character type (the NPC picture).");
        if (string.IsNullOrWhiteSpace(itemTable)) throw new HostingException("Give the seller a goods table name.");
        var name = kind == SellerKind.Shop ? TableSuffix(map.ShopTable, "Shop_")! : TableSuffix(map.SkillShopTable, "SkillShopTalk_")!;
        if (kind == SellerKind.Shop)
        {
            _overrides.Shops.Add(new ShopSellerOverride { MapName = name, NpcType = npcType, PosId = posId, ItemTable = itemTable.Trim(), PurchaseRate = purchaseRate, SellingRate = sellingRate, Script = script ?? string.Empty });
        }
        else
        {
            _overrides.SkillShops.Add(new SkillShopSellerOverride { MapName = name, NpcType = npcType, PosId = posId, ItemTable = itemTable.Trim(), PurchaseRate = purchaseRate, SellingRate = sellingRate });
        }
    }

    public void SetSeller(SellerView seller, string itemTable, float purchaseRate, float sellingRate, string script)
    {
        ArgumentNullException.ThrowIfNull(seller);
        if (seller.Kind == SellerKind.Shop)
        {
            _overrides.Shops.RemoveAll(entry => SameKey(entry.MapName, entry.NpcType, entry.PosId, seller.MapName, seller.NpcType, seller.PosId));
            var original = _source.Shops.FirstOrDefault(candidate => SameKey(candidate.MapName, candidate.NpcType, candidate.PosId, seller.MapName, seller.NpcType, seller.PosId));
            if (original is not null && original.ItemTable == itemTable && original.PurchaseRate == purchaseRate && original.SellingRate == sellingRate && original.Script == script) return;
            _overrides.Shops.Add(new ShopSellerOverride { MapName = seller.MapName, NpcType = seller.NpcType, PosId = seller.PosId, ItemTable = itemTable, PurchaseRate = purchaseRate, SellingRate = sellingRate, Script = script });
        }
        else
        {
            _overrides.SkillShops.RemoveAll(entry => SameKey(entry.MapName, entry.NpcType, entry.PosId, seller.MapName, seller.NpcType, seller.PosId));
            var original = _source.SkillShops.FirstOrDefault(candidate => SameKey(candidate.MapName, candidate.NpcType, candidate.PosId, seller.MapName, seller.NpcType, seller.PosId));
            if (original is not null && original.ItemTable == itemTable && original.PurchaseRate == purchaseRate && original.SellingRate == sellingRate) return;
            _overrides.SkillShops.Add(new SkillShopSellerOverride { MapName = seller.MapName, NpcType = seller.NpcType, PosId = seller.PosId, ItemTable = itemTable, PurchaseRate = purchaseRate, SellingRate = sellingRate });
        }
    }

    public void RemoveSeller(SellerView seller)
    {
        ArgumentNullException.ThrowIfNull(seller);
        if (seller.Kind == SellerKind.Shop)
        {
            _overrides.Shops.RemoveAll(entry => SameKey(entry.MapName, entry.NpcType, entry.PosId, seller.MapName, seller.NpcType, seller.PosId));
            if (_source.Shops.Any(candidate => SameKey(candidate.MapName, candidate.NpcType, candidate.PosId, seller.MapName, seller.NpcType, seller.PosId)))
            {
                _overrides.Shops.Add(new ShopSellerOverride { MapName = seller.MapName, NpcType = seller.NpcType, PosId = seller.PosId, Remove = true });
            }
        }
        else
        {
            _overrides.SkillShops.RemoveAll(entry => SameKey(entry.MapName, entry.NpcType, entry.PosId, seller.MapName, seller.NpcType, seller.PosId));
            if (_source.SkillShops.Any(candidate => SameKey(candidate.MapName, candidate.NpcType, candidate.PosId, seller.MapName, seller.NpcType, seller.PosId)))
            {
                _overrides.SkillShops.Add(new SkillShopSellerOverride { MapName = seller.MapName, NpcType = seller.NpcType, PosId = seller.PosId, Remove = true });
            }
        }
    }

    public void RestoreSeller(SellerView seller)
    {
        ArgumentNullException.ThrowIfNull(seller);
        if (seller.Kind == SellerKind.Shop) _overrides.Shops.RemoveAll(entry => SameKey(entry.MapName, entry.NpcType, entry.PosId, seller.MapName, seller.NpcType, seller.PosId));
        else _overrides.SkillShops.RemoveAll(entry => SameKey(entry.MapName, entry.NpcType, entry.PosId, seller.MapName, seller.NpcType, seller.PosId));
    }

    public IReadOnlyList<(string Map, int NpcType, int PosId, SellerKind Kind)> SellersWithoutMapPoint()
    {
        var found = new List<(string, int, int, SellerKind)>();
        foreach (var map in _source.Maps)
        {
            foreach (var seller in Sellers(map).Where(seller => !seller.HasMapPoint))
            {
                found.Add((map.Name, seller.NpcType, seller.PosId, seller.Kind));
            }
        }

        return found;
    }

    private IReadOnlyList<ShopGoodsEntry> BaseGoods(string table)
    {
        if (_baseGoods.TryGetValue(table, out var cached)) return cached;
        var rows = _source.LoadGoods(new HashSet<string>(StringComparer.Ordinal) { table }).Where(row => row.Table == table).ToList();
        _baseGoods[table] = rows;
        return rows;
    }

    private static string? TableSuffix(string table, string prefix) =>
        table.StartsWith(prefix, StringComparison.Ordinal) && table.Length > prefix.Length ? table[prefix.Length..] : null;

    private static bool SameKey(string mapA, int typeA, int posA, string mapB, int typeB, int posB) =>
        mapA == mapB && typeA == typeB && posA == posB;
}
