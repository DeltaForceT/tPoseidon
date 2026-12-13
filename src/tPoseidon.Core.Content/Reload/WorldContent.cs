using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using tPoseidon.Core.Common;
using tPoseidon.Core.DataCatalog;
using tPoseidon.Core.DataCatalog.Store;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.LibConfig.ServerData;

namespace tPoseidon.Core.Content;

public sealed record MapSignature(string Npcs, string Monsters, string Portals, string Geometry);

public sealed record MapReloadChange(ushort MapId, bool Npcs, bool Monsters, bool Portals, bool Geometry);

public sealed class WorldContent
{
    public required ServerContent Content { get; init; }

    public required StoreCatalog Catalog { get; init; }

    public required IReadOnlyList<MapInfoEntry> Maps { get; init; }

    public required InMemoryNpcPointProvider NpcPoints { get; init; }

    public required InMemoryNpcPointProvider ShopPoints { get; init; }

    public required InMemoryNpcPointProvider SkillShopPoints { get; init; }

    public required JsonMonsterSpawnProvider SpawnPoints { get; init; }

    public required JsonZoneMonsterPoolLookup Pools { get; init; }

    public required JsonPortalLookup Portals { get; init; }

    public required IReadOnlyDictionary<ushort, ZoneGeometry> Geometry { get; init; }

    public required IReadOnlyDictionary<ushort, MapSignature> Signatures { get; init; }

    public required IReadOnlyList<string> Notes { get; init; }
}

public static class WorldContentBuilder
{
    private const string NpcTablePrefix = "NpcTalk_";

    public static WorldContent Build(ServerContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var settings = content.Settings;
        var mapFolder = settings.MapFolder ?? throw new InvalidOperationException("The map folder is not set.");
        var catalog = SharedCatalog.OpenUnregistered(settings.LibConfigPath, SharedCatalog.DefaultCacheDirectory(), content.Supplement);
        var maps = catalog.Maps.ToMapInfo();
        var notes = new List<string>();
        using (Md3MapOverlays.Scope(content.Geometry))
        {
            var npcPoints = Md3PointCatalog.Load(maps.Where(map => map.NpcTable.Length > 0), mapFolder, MapPointTypes.Npc);
            var shopPoints = Md3PointCatalog.Load(maps.Where(map => map.ShopTable.Length > 0), mapFolder, MapPointTypes.Shop);
            var skillShopPoints = Md3PointCatalog.Load(maps.Where(map => map.SkillShopTable.Length > 0), mapFolder, MapPointTypes.SkillShop);
            var scratch = Path.Combine(Path.GetTempPath(), "tposeidon-reload-" + Guid.NewGuid().ToString("N"));
            JsonMonsterSpawnProvider spawns;
            JsonZoneMonsterPoolLookup pools;
            try
            {
                ServerDataGenerator.Generate(maps, catalog.Zones.ToMonsterPools(), mapFolder, scratch);
                spawns = JsonMonsterSpawnProvider.LoadFromFile(Path.Combine(scratch, ServerDataGenerator.MonsterSpawnsFile));
                pools = JsonZoneMonsterPoolLookup.LoadFromFile(Path.Combine(scratch, ServerDataGenerator.ZonePoolsFile));
            }
            finally
            {
                if (Directory.Exists(scratch)) Directory.Delete(scratch, true);
            }

            var portals = JsonPortalLookup.LoadFromMapFiles(maps, mapFolder);
            var geometry = BuildGeometry(content, maps, mapFolder, notes);
            var signatures = Signatures(catalog, maps, npcPoints, shopPoints, skillShopPoints, spawns, pools, portals, geometry);
            return new WorldContent
            {
                Content = content,
                Catalog = catalog,
                Maps = maps,
                NpcPoints = npcPoints,
                ShopPoints = shopPoints,
                SkillShopPoints = skillShopPoints,
                SpawnPoints = spawns,
                Pools = pools,
                Portals = portals,
                Geometry = geometry,
                Signatures = signatures,
                Notes = notes,
            };
        }
    }

    public static IReadOnlyList<MapReloadChange> Compare(WorldContent? before, WorldContent after)
    {
        ArgumentNullException.ThrowIfNull(after);
        var empty = new MapSignature(string.Empty, string.Empty, string.Empty, string.Empty);
        var changes = new List<MapReloadChange>();
        var ids = new SortedSet<ushort>(after.Signatures.Keys);
        if (before is not null) ids.UnionWith(before.Signatures.Keys);
        foreach (var id in ids)
        {
            var old = before is not null && before.Signatures.TryGetValue(id, out var known) ? known : empty;
            var now = after.Signatures.TryGetValue(id, out var current) ? current : empty;
            var change = new MapReloadChange(id, old.Npcs != now.Npcs, old.Monsters != now.Monsters, old.Portals != now.Portals, old.Geometry != now.Geometry);
            if (change.Npcs || change.Monsters || change.Portals || change.Geometry) changes.Add(change);
        }

        return changes;
    }

    private static Dictionary<ushort, ZoneGeometry> BuildGeometry(ServerContent content, IReadOnlyList<MapInfoEntry> maps, string mapFolder, List<string> notes)
    {
        var geometry = new Dictionary<ushort, ZoneGeometry>();
        var covered = ZoneGeometryOverlay.CoveredMaps(content.AcceptedPacks, content.Settings.ContentFolder);
        foreach (var mapId in covered)
        {
            var map = maps.FirstOrDefault(item => item.Id == mapId);
            if (map is null || map.Md3FileName.Trim().Length == 0) continue;
            if (Md3ZoneGeometryReader.Read(ClientFiles.Combine(mapFolder, map.Md3FileName.Trim())) is not { } original) continue;
            geometry[mapId] = ZoneGeometryOverlay.Apply(original, mapId, content.AcceptedPacks, content.Settings.ContentFolder, notes);
        }

        return geometry;
    }

    private static Dictionary<ushort, MapSignature> Signatures(StoreCatalog catalog, IReadOnlyList<MapInfoEntry> maps, InMemoryNpcPointProvider points, InMemoryNpcPointProvider shopPoints, InMemoryNpcPointProvider skillShopPoints, JsonMonsterSpawnProvider spawns, JsonZoneMonsterPoolLookup pools, JsonPortalLookup portals, Dictionary<ushort, ZoneGeometry> geometry)
    {
        var rowsByTable = catalog.Npcs.NpcTalkTables.GroupBy(row => row.MapName, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.OrderBy(row => row.PosId).ToList(), StringComparer.Ordinal);
        var result = new Dictionary<ushort, MapSignature>();
        foreach (var map in maps)
        {
            var table = map.NpcTable.StartsWith(NpcTablePrefix, StringComparison.Ordinal) ? map.NpcTable[NpcTablePrefix.Length..] : map.NpcTable;
            var rows = table.Length > 0 && rowsByTable.TryGetValue(table, out var list) ? list : [];
            var npcPoints = points.IdsOnMap(map.Id).Select(id => points.TryGet(map.Id, id, out var point) ? new { id, point.X, point.Y } : null).ToList();
            var sellerPoints = shopPoints.IdsOnMap(map.Id).Select(id => shopPoints.TryGet(map.Id, id, out var point) ? new { id, point.X, point.Y } : null).ToList();
            var skillSellerPoints = skillShopPoints.IdsOnMap(map.Id).Select(id => skillShopPoints.TryGet(map.Id, id, out var point) ? new { id, point.X, point.Y } : null).ToList();
            var geometrySignature = geometry.TryGetValue(map.Id, out var zone) ? GeometryHash(zone) : string.Empty;
            result[map.Id] = new MapSignature(
                Hash(rows, npcPoints, sellerPoints, skillSellerPoints),
                Hash(spawns.GetSpawnPoints(map.Id), pools.GetByMap(map.Id)),
                Hash(portals.GetEntrances(map.Id)),
                geometrySignature);
        }

        return result;
    }

    private static string GeometryHash(ZoneGeometry geometry)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(geometry.CellAttributes);
        hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new object[] { geometry.Regions, geometry.Points }));
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static string Hash(params object?[] parts) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(parts))));
}
