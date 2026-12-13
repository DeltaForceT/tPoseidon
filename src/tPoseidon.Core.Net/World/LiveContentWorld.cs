using tPoseidon.Core.Content;
using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.Game.Shop;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Net.World;

public sealed class LiveContentWorldParts
{
    public required InMemoryNpcTalkLookup NpcTalk { get; init; }

    public required InMemoryNpcMsgLookup NpcMsg { get; init; }

    public required InMemoryCharacterInfoLookup Characters { get; init; }

    public required InMemoryNpcPointProvider NpcPoints { get; init; }

    public required JsonMonsterSpawnProvider SpawnPoints { get; init; }

    public required JsonZoneMonsterPoolLookup Pools { get; init; }

    public required WorldEntityStore Entities { get; init; }

    public required NpcManager Npcs { get; init; }

    public required MonsterManager Monsters { get; init; }

    public required ZoneManager Zones { get; init; }

    public required Action<IPortalLookup> SetPortals { get; init; }

    public required Func<ushort, ZoneGeometry?> GetGeometry { get; init; }

    public required Action<ushort, ZoneGeometry> SetGeometry { get; init; }

    public required Action<NpcEntity> NpcRemoved { get; init; }

    public required Action<NpcEntity> NpcPlaced { get; init; }

    public required Action<MonsterEntity> MonsterRemoved { get; init; }

    public InMemoryNpcPointProvider? ShopPoints { get; init; }

    public InMemoryNpcPointProvider? SkillShopPoints { get; init; }

    public ShopManager? Shops { get; init; }

    public SkillShopManager? SkillShops { get; init; }

    public Action<ushort, ushort>? SellerRemoved { get; init; }

    public Action<ShopEntity>? ShopPlaced { get; init; }

    public Action<SkillShopEntity>? SkillShopPlaced { get; init; }

    public Func<WorldContent, IReadOnlyList<NpcTalkEntry>, IEnumerable<NpcTalkEntry>>? NpcRows { get; init; }

    public Action<InMemoryNpcTalkLookup>? NpcRowsReplaced { get; init; }

    public Action<ushort>? ReleaseId { get; init; }

    public required Action<ushort, WorldContent> ConfigureMonsters { get; init; }
}

public sealed class LiveContentWorld(LiveContentWorldParts parts) : IContentWorld
{
    private const string NpcTablePrefix = "NpcTalk_";

    private readonly Dictionary<ushort, ZoneGeometry> _originalGeometry = [];

    public ContentWorldOutcome Apply(WorldContent content, IReadOnlyList<MapReloadChange> changes)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(changes);
        var rows = content.Catalog.Npcs.NpcTalkTables;
        parts.NpcTalk.Replace(parts.NpcRows is null ? rows : parts.NpcRows(content, rows));
        parts.NpcRowsReplaced?.Invoke(parts.NpcTalk);
        parts.NpcMsg.Replace(content.Catalog.Npcs.NpcMsgTables);
        parts.Characters.Replace(content.Catalog.Npcs.CharacterInfo);
        parts.NpcPoints.Replace(content.NpcPoints);
        parts.ShopPoints?.Replace(content.ShopPoints);
        parts.SkillShopPoints?.Replace(content.SkillShopPoints);
        parts.SpawnPoints.Replace(content.SpawnPoints);
        parts.Pools.Replace(content.Pools);
        parts.SetPortals(content.Portals);
        var placed = 0;
        var removed = 0;
        var respawned = 0;
        foreach (var change in changes)
        {
            var map = content.Maps.FirstOrDefault(item => item.Id == change.MapId);
            if (change.Geometry) ApplyGeometry(change.MapId, content);
            if (change.Portals) parts.Zones.SetPortals(change.MapId, content.Portals.GetEntrances(change.MapId));
            if (change.Npcs && map is not null)
            {
                var (added, gone) = ReplaceNpcs(map);
                var (sellersAdded, sellersGone) = ReplaceSellers(map);
                placed += added + sellersAdded;
                removed += gone + sellersGone;
            }

            if (change.Monsters) respawned += ReplaceMonsters(change.MapId, content);
        }

        return new ContentWorldOutcome(placed, removed, respawned);
    }

    public ContentWorldOutcome RefreshPeople(IReadOnlyList<NpcTalkEntry> rows, IEnumerable<MapInfoEntry> maps)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(maps);
        parts.NpcTalk.Replace(rows);
        parts.NpcRowsReplaced?.Invoke(parts.NpcTalk);
        var placed = 0;
        var removed = 0;
        foreach (var map in maps)
        {
            var (added, gone) = ReplaceNpcs(map);
            placed += added;
            removed += gone;
        }

        return new ContentWorldOutcome(placed, removed, 0);
    }

    private void ApplyGeometry(ushort mapId, WorldContent content)
    {
        if (content.Geometry.TryGetValue(mapId, out var geometry))
        {
            if (!_originalGeometry.ContainsKey(mapId) && parts.GetGeometry(mapId) is { } current) _originalGeometry[mapId] = current;
            parts.SetGeometry(mapId, geometry);
        }
        else if (_originalGeometry.Remove(mapId, out var original))
        {
            parts.SetGeometry(mapId, original);
        }
    }

    private (int Placed, int Removed) ReplaceNpcs(MapInfoEntry map)
    {
        var table = map.NpcTable.StartsWith(NpcTablePrefix, StringComparison.Ordinal) ? map.NpcTable[NpcTablePrefix.Length..] : map.NpcTable;
        var wanted = table.Length == 0 ? [] : parts.NpcTalk.GetAllByMap(table).Where(row => NpcManager.IsValidChrType(row.Type) && parts.NpcPoints.TryGet(map.Id, (ushort)row.PosId, out _)).ToList();
        var removed = 0;
        foreach (var npc in parts.Entities.InMap(map.Id).Where(item => item.Source is NpcTalkEntry).ToList())
        {
            var row = (NpcTalkEntry)npc.Source!;
            var keep = parts.NpcPoints.TryGet(map.Id, npc.PosId, out var point) && point == npc.Spawn && wanted.Remove(row);
            if (keep) continue;
            if (!parts.Entities.Remove(npc.EntityId)) continue;
            parts.NpcRemoved(npc);
            parts.ReleaseId?.Invoke(npc.EntityId);
            removed++;
        }

        var placed = 0;
        foreach (var row in wanted)
        {
            if (parts.Npcs.CreateNpc(map.Id, row) is not { } npc) continue;
            parts.NpcPlaced(npc);
            placed++;
        }

        return (placed, removed);
    }

    private (int Placed, int Removed) ReplaceSellers(MapInfoEntry map)
    {
        var placed = 0;
        var removed = 0;
        if (parts.Shops is not null)
        {
            var change = parts.Shops.RefreshMap(map.Id, map.ShopTable);
            foreach (var shop in change.Removed) parts.SellerRemoved?.Invoke(map.Id, shop.EntityId);
            foreach (var shop in change.Placed) parts.ShopPlaced?.Invoke(shop);
            removed += change.Removed.Count;
            placed += change.Placed.Count;
        }

        if (parts.SkillShops is not null)
        {
            var change = parts.SkillShops.RefreshMap(map.Id, map.SkillShopTable);
            foreach (var shop in change.Removed) parts.SellerRemoved?.Invoke(map.Id, shop.EntityId);
            foreach (var shop in change.Placed) parts.SkillShopPlaced?.Invoke(shop);
            removed += change.Removed.Count;
            placed += change.Placed.Count;
        }

        return (placed, removed);
    }

    private int ReplaceMonsters(ushort mapId, WorldContent content)
    {
        var removed = 0;
        foreach (var monster in parts.Monsters.GetByMap(mapId).Where(item => !item.GameMasterCreated && !item.IsBoss && item.InstanceKey == 0).ToList())
        {
            if (!parts.Monsters.Remove(monster.EntityId)) continue;
            parts.MonsterRemoved(monster);
            removed++;
        }

        parts.ConfigureMonsters(mapId, content);
        return removed;
    }
}
