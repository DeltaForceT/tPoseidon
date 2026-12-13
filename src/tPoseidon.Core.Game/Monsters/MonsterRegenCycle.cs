using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Monsters;

public sealed record MonsterRegenRow(int MonsterId, int Region, int Average, int Max, float Ratio, bool Timer = false);

public sealed class MonsterRegenCycle
{
    public const int FirstFieldMonsterId = 2000;
    public const int LastFieldMonsterId = 3434;
    public const int FirstSpecialMonsterId = 16000;
    public const int LastSpecialMonsterId = 16998;
    public const int VisitorRegion = -1;

    private readonly MonsterManager _monsters;
    private readonly IMonsterParamLookup _catalog;
    private readonly Random _rng;
    private readonly object _gate = new();
    private readonly Dictionary<(ushort Map, ushort Key), Zone> _zones = new();
    private readonly Dictionary<ushort, Zone> _templates = new();

    public Func<int, int, bool>? TimerBlocks { get; set; }

    public MonsterRegenCycle(MonsterManager monsters, IMonsterParamLookup catalog, Random? rng = null)
    {
        ArgumentNullException.ThrowIfNull(monsters);
        ArgumentNullException.ThrowIfNull(catalog);
        _monsters = monsters;
        _catalog = catalog;
        _rng = rng ?? new Random();
    }

    public IReadOnlyCollection<ushort> MapIds
    {
        get
        {
            lock (_gate)
            {
                return _templates.Where(pair => !pair.Value.PerInstance).Select(pair => pair.Key).ToArray();
            }
        }
    }

    public IReadOnlyCollection<ushort> InstancedMapIds
    {
        get
        {
            lock (_gate)
            {
                return _templates.Where(pair => pair.Value.PerInstance).Select(pair => pair.Key).ToArray();
            }
        }
    }

    public static bool IsSpawnableId(int monsterId) =>
        (monsterId >= FirstFieldMonsterId && monsterId <= LastFieldMonsterId)
        || (monsterId >= FirstSpecialMonsterId && monsterId <= LastSpecialMonsterId);

    public void Configure(ushort mapId, int mapCap, IReadOnlyList<MonsterRegenRow> rows, ZoneGeometry? geometry, bool perInstance = false, bool refills = true)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var ratioSum = 0f;
        foreach (var row in rows) ratioSum += row.Ratio;

        lock (_gate)
        {
            var template = new Zone
            {
                Cap = mapCap,
                Rows = rows.ToArray(),
                RatioSum = ratioSum,
                SpawnPoints = new ZoneSpawnPoints(geometry),
                PerInstance = perInstance,
                Refills = refills,
                Visitors = !perInstance && _templates.TryGetValue(mapId, out var before) ? before.Visitors : new Dictionary<int, int>(),
            };
            _templates[mapId] = template;
            _zones[(mapId, 0)] = template;
        }
    }

    public bool SetVisitors(ushort mapId, IReadOnlyDictionary<int, int> visitors, ZoneGeometry? geometry)
    {
        ArgumentNullException.ThrowIfNull(visitors);
        lock (_gate)
        {
            if (!_templates.TryGetValue(mapId, out var template))
            {
                if (visitors.Count == 0) return true;
                template = new Zone { Cap = 0, Rows = [], RatioSum = 0, SpawnPoints = new ZoneSpawnPoints(geometry) };
                _templates[mapId] = template;
                _zones[(mapId, 0)] = template;
            }

            if (template.PerInstance) return false;
            template.Visitors = visitors.ToDictionary();
            template.Full = false;
            return true;
        }
    }

    public IReadOnlyList<MonsterEntity> Pass(ushort mapId, ushort instanceKey = 0)
    {
        var born = new List<MonsterEntity>();
        lock (_gate)
        {
            if (!_templates.TryGetValue(mapId, out var template)) return born;
            if (template.PerInstance != (instanceKey != 0)) return born;
            if (!_zones.TryGetValue((mapId, instanceKey), out var zone))
            {
                zone = template.CopyEmpty();
                _zones[(mapId, instanceKey)] = zone;
            }
            if (zone.Full) return born;
            var refused = false;
            foreach (var (visitor, wanted) in zone.Visitors)
            {
                var key = (visitor, VisitorRegion);
                var here = zone.Counts.GetValueOrDefault(key);
                if (here >= wanted) continue;
                if (Born(mapId, instanceKey, zone, visitor, VisitorRegion) is not { } monster)
                {
                    refused = true;
                    continue;
                }
                zone.Counts[key] = here + 1;
                born.Add(monster);
            }

            var visitorsBorn = born.Count;
            if (zone.Settled) return born;
            if (zone.Alive >= zone.Cap)
            {
                zone.Settled = !zone.Refills;
                zone.Full = born.Count == 0 && !refused;
                return born;
            }

            foreach (var row in zone.Rows)
            {
                if (row.Timer && TimerBlocks is { } blocks && blocks(mapId, row.MonsterId))
                {
                    refused = true;
                    continue;
                }
                var key = (row.MonsterId, row.Region);
                zone.Counts.TryGetValue(key, out var count);
                if (count >= row.Max) continue;
                if (row.Average < 1)
                {
                    if (row.Ratio <= 0 || zone.RatioSum <= 0) continue;
                    var share = (int)(zone.Cap * row.Ratio / zone.RatioSum);
                    if (count >= share) continue;
                }
                else if (count >= row.Average)
                {
                    continue;
                }

                if (Born(mapId, instanceKey, zone, row.MonsterId, row.Region) is not { } monster)
                {
                    refused = true;
                    continue;
                }

                zone.Counts[key] = count + 1;
                zone.Alive++;
                born.Add(monster);
            }
            if (!zone.Refills && (born.Count == visitorsBorn || zone.Alive >= zone.Cap)) zone.Settled = true;
            zone.Full = born.Count == 0 && !refused;
        }
        return born;
    }

    private MonsterEntity? Born(ushort mapId, ushort instanceKey, Zone zone, int monsterId, int region)
    {
        if (!IsSpawnableId(monsterId)) return null;
        var definition = _catalog.GetById(monsterId);
        if (definition is null || definition.Type == (int)MonsterAType.BossMonster) return null;
        var (x, y) = zone.SpawnPoints.Pick(region, _rng);
        return _monsters.Spawn(monsterId, mapId, x, y, spawnPointId: null, explicitEntityId: null, regionId: region, instanceKey: instanceKey);
    }

    public void Reopen(ushort mapId)
    {
        lock (_gate)
        {
            if (_zones.TryGetValue((mapId, 0), out var zone) && !zone.Refills) zone.Settled = false;
        }
    }

    public void Release(MonsterEntity monster)
    {
        ArgumentNullException.ThrowIfNull(monster);
        lock (_gate)
        {
            if (!_zones.TryGetValue((monster.MapId, monster.InstanceKey), out var zone)) return;
            var key = (monster.MonsterParamId, monster.RegionId);
            if (!zone.Counts.TryGetValue(key, out var count) || count < 1) return;
            zone.Counts[key] = count - 1;
            zone.Full = false;
            if (monster.RegionId != VisitorRegion) zone.Alive--;
        }
    }

    public IReadOnlyCollection<ushort> InstanceKeysOf(ushort mapId)
    {
        lock (_gate)
        {
            return _zones.Keys.Where(key => key.Map == mapId && key.Key != 0).Select(key => key.Key).ToArray();
        }
    }

    public void Drop(ushort mapId, ushort instanceKey)
    {
        if (instanceKey == 0) return;
        lock (_gate)
        {
            _zones.Remove((mapId, instanceKey));
        }
    }

    private sealed class Zone
    {
        public bool PerInstance { get; init; }
        public bool Refills { get; init; } = true;
        public bool Settled { get; set; }
        public bool Full { get; set; }
        public IReadOnlyDictionary<int, int> Visitors { get; set; } = new Dictionary<int, int>();

        public Zone CopyEmpty() => new()
        {
            Cap = Cap,
            Rows = Rows,
            RatioSum = RatioSum,
            SpawnPoints = SpawnPoints,
            PerInstance = PerInstance,
            Refills = Refills,
        };

        public required int Cap { get; init; }
        public required MonsterRegenRow[] Rows { get; init; }
        public required float RatioSum { get; init; }
        public required ZoneSpawnPoints SpawnPoints { get; init; }
        public Dictionary<(int MonsterId, int Region), int> Counts { get; } = new();
        public int Alive { get; set; }
    }
}
