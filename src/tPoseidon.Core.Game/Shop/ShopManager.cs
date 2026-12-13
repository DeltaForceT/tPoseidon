using System.Collections.Concurrent;
using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Shop;

public sealed record UnplacedSeller(ushort MapId, string MapName, int NpcType, int PosId);

public sealed record ShopRefresh(int Placed, int Removed, IReadOnlyList<UnplacedSeller> Unplaced);

public sealed record SellerMapChange<TEntity>(IReadOnlyList<TEntity> Removed, IReadOnlyList<TEntity> Placed);

public sealed class ShopManager
{
    public const string ShopTablePrefix = "Shop_";

    private readonly IShopZoneLookup _shopCatalog;
    private readonly INpcPointProvider _points;
    private readonly IdAllocator _ids;
    private readonly Action<string>? _log;
    private readonly List<UnplacedSeller> _unplaced = new();

    private readonly ConcurrentDictionary<ushort, ShopEntity> _byEntityId = new();
    private readonly ConcurrentDictionary<(ushort MapId, int NpcType, int PosId), ushort> _entityIdByKey = new();

    public ShopManager(
        IShopZoneLookup shopCatalog,
        INpcPointProvider points,
        IdAllocator ids,
        Action<string>? log = null)
    {
        _shopCatalog = shopCatalog ?? throw new ArgumentNullException(nameof(shopCatalog));
        _points = points ?? throw new ArgumentNullException(nameof(points));
        _ids = ids ?? throw new ArgumentNullException(nameof(ids));
        _log = log;
    }

    public int Count => _byEntityId.Count;

    public IReadOnlyList<UnplacedSeller> Unplaced
    {
        get
        {
            lock (_unplaced) return _unplaced.ToArray();
        }
    }

    public ShopEntity? Get(ushort entityId) =>
        _byEntityId.TryGetValue(entityId, out var s) ? s : null;

    public IReadOnlyList<ShopEntity> GetByMap(ushort mapId) =>
        _byEntityId.Values.Where(s => s.MapId == mapId).ToArray();

    public ShopEntity? GetByKey(ushort mapId, int npcType, int posId)
    {
        if (_entityIdByKey.TryGetValue((mapId, npcType, posId), out var entityId)
            && _byEntityId.TryGetValue(entityId, out var entity))
        {
            return entity;
        }
        return null;
    }

    public ShopEntity? CreateShop(ushort mapId, string libconfigMapName, ShopZoneEntry row, ushort? reuseEntityId = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(libconfigMapName);
        ArgumentNullException.ThrowIfNull(row);

        if (!_points.TryGet(mapId, (ushort)row.PosId, out var point))
        {
            _log?.Invoke(
                $"ShopManager: not found Shop Point, MapId={mapId}, MapName={libconfigMapName}, NpcType={row.NpcType}, PosId={row.PosId} — not placed (no map point)");
            lock (_unplaced) _unplaced.Add(new UnplacedSeller(mapId, libconfigMapName, row.NpcType, row.PosId));
            return null;
        }

        var entityId = reuseEntityId ?? _ids.NewId();
        var entity = new ShopEntity
        {
            EntityId = entityId,
            MapId = mapId,
            NpcType = row.NpcType,
            PosId = row.PosId,
            PurchaseRate = row.PurchaseRate,
            SellingRate = row.SellingRate,
            ItemTable = row.ItemTable,
            Script = row.Script,
            SpawnX = (ushort)point.X,
            SpawnY = (ushort)point.Y,
        };

        _byEntityId[entityId] = entity;
        _entityIdByKey[(mapId, row.NpcType, row.PosId)] = entityId;
        return entity;
    }

    public IReadOnlyList<ShopEntity> PreloadMap(ushort mapId, string libconfigMapName)
    {
        ArgumentException.ThrowIfNullOrEmpty(libconfigMapName);

        var rows = _shopCatalog.GetByMap(libconfigMapName);
        var created = new List<ShopEntity>(rows.Count);
        foreach (var row in rows)
        {
            var shop = CreateShop(mapId, libconfigMapName, row);
            if (shop is not null) created.Add(shop);
        }
        return created;
    }

    public IReadOnlyList<ShopEntity> PreloadShopTable(ushort mapId, string shopTable)
    {
        ArgumentNullException.ThrowIfNull(shopTable);
        if (!shopTable.StartsWith(ShopTablePrefix, StringComparison.Ordinal) || shopTable.Length == ShopTablePrefix.Length)
        {
            return Array.Empty<ShopEntity>();
        }
        return PreloadMap(mapId, shopTable[ShopTablePrefix.Length..]);
    }

    public ShopRefresh Refresh(IEnumerable<(ushort MapId, string ShopTable)> maps)
    {
        ArgumentNullException.ThrowIfNull(maps);
        lock (_unplaced) _unplaced.Clear();
        var wanted = new List<(ushort MapId, string MapName, ShopZoneEntry Row)>();
        foreach (var (mapId, table) in maps)
        {
            if (!table.StartsWith(ShopTablePrefix, StringComparison.Ordinal) || table.Length == ShopTablePrefix.Length) continue;
            var name = table[ShopTablePrefix.Length..];
            foreach (var row in _shopCatalog.GetByMap(name)) wanted.Add((mapId, name, row));
        }
        var keys = wanted.Select(entry => (entry.MapId, entry.Row.NpcType, entry.Row.PosId)).ToHashSet();
        var removed = 0;
        foreach (var existing in _byEntityId.Values.ToArray())
        {
            if (keys.Contains((existing.MapId, existing.NpcType, existing.PosId))) continue;
            Remove(existing.EntityId);
            removed++;
        }
        var placed = 0;
        foreach (var (mapId, name, row) in wanted)
        {
            var keptId = _entityIdByKey.TryGetValue((mapId, row.NpcType, row.PosId), out var existingId) ? existingId : (ushort?)null;
            if (CreateShop(mapId, name, row, keptId) is not null) placed++;
            else if (keptId is { } lost) Remove(lost);
        }
        return new ShopRefresh(placed, removed, Unplaced);
    }

    public SellerMapChange<ShopEntity> RefreshMap(ushort mapId, string shopTable)
    {
        ArgumentNullException.ThrowIfNull(shopTable);
        lock (_unplaced) _unplaced.RemoveAll(item => item.MapId == mapId);
        var named = shopTable.StartsWith(ShopTablePrefix, StringComparison.Ordinal) && shopTable.Length > ShopTablePrefix.Length;
        var name = named ? shopTable[ShopTablePrefix.Length..] : string.Empty;
        var wanted = named ? _shopCatalog.GetByMap(name).ToList() : [];
        var removed = new List<ShopEntity>();
        foreach (var existing in GetByMap(mapId))
        {
            var index = wanted.FindIndex(row => row.NpcType == existing.NpcType && row.PosId == existing.PosId);
            var stays = index >= 0 && _points.TryGet(mapId, (ushort)wanted[index].PosId, out var point) && (ushort)point.X == existing.SpawnX && (ushort)point.Y == existing.SpawnY;
            if (stays)
            {
                wanted.RemoveAt(index);
                continue;
            }

            Remove(existing.EntityId);
            removed.Add(existing);
        }

        var placed = new List<ShopEntity>();
        foreach (var row in wanted)
        {
            if (CreateShop(mapId, name, row) is { } shop) placed.Add(shop);
        }

        return new SellerMapChange<ShopEntity>(removed, placed);
    }

    public bool Remove(ushort entityId)
    {
        if (!_byEntityId.TryRemove(entityId, out var entity)) return false;
        _entityIdByKey.TryRemove((entity.MapId, entity.NpcType, entity.PosId), out _);
        _ids.Release(entityId);
        return true;
    }
}
