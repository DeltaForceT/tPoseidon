using System.Collections.Concurrent;
using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Monsters;

public enum BossAreaEventKind
{
    Spawned,
    Killed,
}

public readonly record struct BossAreaEvent(BossAreaEventKind Kind, ushort MapId, ushort InstanceKey, bool PerInstance);

public sealed class BossSpawnCycle
{
    public const int MinimumSpawnGapMs = 20000;

    private readonly MonsterManager _monsters;
    private readonly IMonsterParamLookup _catalog;
    private readonly Random _rng;
    private readonly object _gate = new();
    private readonly Dictionary<(ushort MapId, ushort InstanceKey), Zone> _zones = new();
    private readonly HashSet<(ushort MapId, ushort Room)> _held = new();
    private readonly ConcurrentQueue<BossAreaEvent> _areaEvents = new();

    public BossSpawnCycle(MonsterManager monsters, IMonsterParamLookup catalog, Random? rng = null)
    {
        ArgumentNullException.ThrowIfNull(monsters);
        ArgumentNullException.ThrowIfNull(catalog);
        _monsters = monsters;
        _catalog = catalog;
        _rng = rng ?? new Random();
    }

    public bool TryTakeAreaEvent(out BossAreaEvent areaEvent) => _areaEvents.TryDequeue(out areaEvent);

    public IReadOnlyCollection<ushort> MapIds
    {
        get
        {
            lock (_gate)
            {
                return _zones.Where(entry => entry.Key.InstanceKey == 0 && !entry.Value.PerInstance).Select(entry => entry.Key.MapId).ToArray();
            }
        }
    }

    public IReadOnlyCollection<ushort> InstancedMapIds
    {
        get
        {
            lock (_gate)
            {
                return _zones.Where(entry => entry.Key.InstanceKey == 0 && entry.Value.PerInstance).Select(entry => entry.Key.MapId).ToArray();
            }
        }
    }

    public void Configure(ushort mapId, IReadOnlyList<BossSpawnTableEntry> rows, ZoneGeometry? geometry, bool refills = true, bool perInstance = false)
    {
        ArgumentNullException.ThrowIfNull(rows);
        lock (_gate)
        {
            _zones[(mapId, 0)] = new Zone
            {
                SpawnPoints = new ZoneSpawnPoints(geometry),
                Slots = rows.Select(row => new Slot(row)).ToArray(),
                Refills = refills,
                PerInstance = perInstance,
            };
        }
    }

    public void HoldRooms(ushort mapId, IReadOnlyCollection<ushort> closingRooms)
    {
        ArgumentNullException.ThrowIfNull(closingRooms);
        lock (_gate)
        {
            _held.RemoveWhere(entry => entry.MapId == mapId && !closingRooms.Contains(entry.Room));
            foreach (var room in closingRooms) _held.Add((mapId, room));
        }
    }

    public IReadOnlyList<MonsterEntity> Check(ushort mapId, long nowMs, ushort instanceKey = 0)
    {
        var born = new List<MonsterEntity>();
        lock (_gate)
        {
            if (_held.Contains((mapId, instanceKey)) || !_zones.TryGetValue((mapId, 0), out var template)) return born;
            if (template.PerInstance != (instanceKey != 0)) return born;
            if (!_zones.TryGetValue((mapId, instanceKey), out var zone))
            {
                zone = template.CopyEmpty();
                _zones[(mapId, instanceKey)] = zone;
            }
            foreach (var slot in zone.Slots)
            {
                slot.ArmedMs ??= nowMs;
                if (nowMs - slot.ArmedMs.Value < (long)slot.Row.CheckSeconds * 1000) continue;
                var missing = slot.Row.Count - slot.Alive;
                if (slot.Spawned && !zone.Refills) continue;
                if (missing < 1 || nowMs - slot.LastSpawnMs <= MinimumSpawnGapMs) continue;
                slot.ArmedMs = nowMs;
                slot.LastSpawnMs = nowMs;
                if (_catalog.GetById(slot.Row.MonsterId) is null) continue;
                for (var i = 0; i < missing; i++)
                {
                    var (x, y) = zone.SpawnPoints.Pick(slot.Row.Region, _rng);
                    var monster = _monsters.Spawn(
                        slot.Row.MonsterId, mapId, x, y, spawnPointId: null, explicitEntityId: null, regionId: slot.Row.Region, instanceKey: instanceKey);
                    if (monster is null) continue;
                    slot.Alive++;
                    slot.Spawned = true;
                    born.Add(monster);
                }
                _areaEvents.Enqueue(new BossAreaEvent(BossAreaEventKind.Spawned, mapId, instanceKey, zone.PerInstance));
            }
        }
        return born;
    }

    public void Reopen(ushort mapId)
    {
        lock (_gate)
        {
            if (!_zones.TryGetValue((mapId, 0), out var zone) || zone.Refills || zone.PerInstance) return;
            foreach (var slot in zone.Slots) slot.Spawned = false;
        }
    }

    public void Release(MonsterEntity monster, bool killed = false)
    {
        ArgumentNullException.ThrowIfNull(monster);
        lock (_gate)
        {
            if (!_zones.TryGetValue((monster.MapId, monster.InstanceKey), out var zone)) return;
            foreach (var slot in zone.Slots)
            {
                if (slot.Row.MonsterId != monster.MonsterParamId || slot.Row.Region != monster.RegionId || slot.Alive < 1) continue;
                slot.Alive--;
                if (killed) _areaEvents.Enqueue(new BossAreaEvent(BossAreaEventKind.Killed, monster.MapId, monster.InstanceKey, zone.PerInstance));
                return;
            }
        }
    }

    public IReadOnlyCollection<ushort> InstanceKeysOf(ushort mapId)
    {
        lock (_gate)
        {
            return _zones.Keys.Where(key => key.MapId == mapId && key.InstanceKey != 0).Select(key => key.InstanceKey).ToArray();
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
        public required ZoneSpawnPoints SpawnPoints { get; init; }
        public required Slot[] Slots { get; init; }
        public bool Refills { get; init; } = true;
        public bool PerInstance { get; init; }

        public Zone CopyEmpty() => new()
        {
            SpawnPoints = SpawnPoints,
            Slots = Slots.Select(slot => new Slot(slot.Row)).ToArray(),
            Refills = Refills,
            PerInstance = PerInstance,
        };
    }

    private sealed class Slot
    {
        public Slot(BossSpawnTableEntry row) => Row = row;

        public BossSpawnTableEntry Row { get; }
        public long? ArmedMs { get; set; }
        public int Alive { get; set; }
        public bool Spawned { get; set; }
        public long LastSpawnMs { get; set; } = long.MinValue / 2;
    }
}
