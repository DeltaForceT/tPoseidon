using System.Collections.Concurrent;
using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Monsters;

public sealed class MonsterManager : IMonsterEntityProvider
{
    private readonly IMonsterParamLookup _catalog;
    private readonly IMonItemDropInfoLookup? _dropCatalog;
    private readonly MonsterOverridesProvider? _monsterOverrides;
    private readonly IdAllocator _idAllocator;
    private readonly Func<long>? _damageLimit;
    private readonly IMonsterDamageObserver? _damageObserver;
    private readonly ConcurrentDictionary<ushort, MonsterEntity> _byEntityId = new();
    private readonly ConcurrentDictionary<ushort, ConcurrentDictionary<ushort, MonsterEntity>> _byMap = new();
    private readonly ConcurrentDictionary<ushort, MonsterEntity> _bosses = new();
    private readonly ConcurrentDictionary<ushort, IMonsterStrategy> _strategyByEntityId = new();
    private readonly ConcurrentDictionary<ushort, GroundItem> _groundItems = new();
    private readonly Random _rng;

    public MonsterManager(
        IMonsterParamLookup catalog,
        IdAllocator idAllocator,
        IMonItemDropInfoLookup? dropCatalog = null,
        MonsterOverridesProvider? monsterOverrides = null,
        int? rngSeed = null,
        Func<long>? damageLimit = null,
        IMonsterDamageObserver? damageObserver = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(idAllocator);
        _catalog = catalog;
        _dropCatalog = dropCatalog;
        _monsterOverrides = monsterOverrides;
        _idAllocator = idAllocator;
        _damageLimit = damageLimit;
        _damageObserver = damageObserver;
        _rng = rngSeed is int s ? new Random(s) : new Random();
    }

    public event Action<MonsterEntity>? MonsterSpawned;
    public event Action<MonsterEntity, ushort, long>? MonsterDamaged;
    public event Action<MonsterEntity, ushort>? MonsterKilled;
    public event Action<ushort>? MonsterRemoved;

    public int Count => _byEntityId.Count;

    public IReadOnlyDictionary<int, BossLifeProfile> BossLives { get; set; } = new Dictionary<int, BossLifeProfile>();

    public BossEventOutbox BossEvents { get; } = new();

    public IReadOnlyCollection<MonsterEntity> All => _byEntityId.Select(static pair => pair.Value).ToArray();

    public IReadOnlyCollection<MonsterEntity> Bosses => _bosses.Select(static pair => pair.Value).ToArray();

    public MonsterParamEntry? Param(int monsterParamId) => _catalog.GetById(monsterParamId);

    public IReadOnlyCollection<(ushort MapId, ushort InstanceKey)> LiveScenes() =>
        _byEntityId.Values.Where(static monster => !monster.IsDead).Select(static monster => (monster.MapId, monster.InstanceKey)).Distinct().ToArray();

    public MonsterEntity? Get(ushort entityId) =>
        _byEntityId.TryGetValue(entityId, out var m) ? m : null;

    public IReadOnlyCollection<MonsterEntity> GetByMap(ushort mapId) =>
        _byMap.TryGetValue(mapId, out var onMap)
            ? onMap.Select(static pair => pair.Value).Where(static m => !m.IsDead).ToArray()
            : Array.Empty<MonsterEntity>();

    public IReadOnlyCollection<MonsterEntity> GetByScene(ushort mapId, ushort instanceKey) =>
        _byMap.TryGetValue(mapId, out var onMap)
            ? onMap.Select(static pair => pair.Value).Where(m => m.InstanceKey == instanceKey && !m.IsDead).ToArray()
            : Array.Empty<MonsterEntity>();

    public int CountInScene(ushort mapId, ushort instanceKey)
    {
        if (!_byMap.TryGetValue(mapId, out var onMap)) return 0;
        var count = 0;
        foreach (var (_, monster) in onMap)
        {
            if (monster.InstanceKey == instanceKey && !monster.IsDead) count++;
        }
        return count;
    }

    public IReadOnlyCollection<ushort> PrivateRoomsOn(ushort mapId)
    {
        if (!_byMap.TryGetValue(mapId, out var onMap) || onMap.IsEmpty) return Array.Empty<ushort>();
        var rooms = new HashSet<ushort>();
        foreach (var (_, monster) in onMap)
        {
            if (monster.InstanceKey != 0) rooms.Add(monster.InstanceKey);
        }
        return rooms;
    }

    public MonsterEntity? Spawn(int monsterParamId, ushort mapId, ushort x, ushort y, ushort? spawnPointId = null)
        => Spawn(monsterParamId, mapId, x, y, spawnPointId, explicitEntityId: null);

    public MonsterEntity? Spawn(int monsterParamId, ushort mapId, ushort x, ushort y, ushort? spawnPointId, ushort? explicitEntityId)
        => Spawn(monsterParamId, mapId, x, y, spawnPointId, explicitEntityId, regionId: 0);

    public MonsterEntity? Spawn(int monsterParamId, ushort mapId, ushort x, ushort y, ushort? spawnPointId, ushort? explicitEntityId, int regionId, ushort instanceKey = 0, bool gameMasterCreated = false)
    {
        var def = _catalog.GetById(monsterParamId);
        if (def is null) return null;

        var ovr = _monsterOverrides?.Current.Get(monsterParamId);
        var name = ovr?.Name ?? def.Name;
        var level = ovr?.Level ?? def.Level;
        var isBoss = ovr?.IsBoss ?? def.IsBoss;
        var maxHp = ResolveMaxHpWithOverride(def, ovr);
        var maxMp = ovr?.MaxMpLv is { } overriddenMp ? Math.Max(0, overriddenMp) : ResolveMaxMp(def);

        var entityId = explicitEntityId ?? _idAllocator.NewId();
        var atype = MonsterStrategyFactory.FromByte((byte)def.Type);
        var entity = new MonsterEntity
        {
            EntityId = entityId,
            MapId = mapId,
            MonsterParamId = monsterParamId,
            Name = name,
            SpawnX = x,
            SpawnY = y,
            MaxHp = maxHp,
            Level = level,
            SpawnPointId = spawnPointId ?? 0,
            RegionId = regionId,
            InstanceKey = instanceKey,
            GameMasterCreated = gameMasterCreated,
            IsBoss = isBoss,
            Atype = atype,
            AiViewRange = def.AiViewRange,
            HpRecoveryAmount = MonsterNaturalRecovery.Amounts(MonsterNaturalRecovery.SpawnFType, def.HpRegen, def.MpRegen).Hp,
            MaxMp = maxMp,
            MpRecoveryAmount = MonsterNaturalRecovery.Amounts(MonsterNaturalRecovery.SpawnFType, def.HpRegen, def.MpRegen).Mp,
            DamageLimit = _damageLimit,
            DamageObserver = _damageObserver,
        };
        entity.InitHp(maxHp);
        entity.InitMp(maxMp);
        entity.InitPosition(x, y);
        entity.InitSpeed(ClientSpeed.Drawn(def.WalkSpeed));
        if (HasBossLives(atype) && BossLives.TryGetValue(monsterParamId, out var bossProfile))
        {
            entity.AttachBoss(bossProfile, BossEvents, BossElements.CodeOf);
        }

        if (atype == MonsterAType.HarconMonster) entity.GrantPlainBars(MonsterEntity.HarconBarCount);

        var strategy = MonsterStrategyFactory.Create(atype);
        strategy.OnSpawn(entity);

        if (_byEntityId.TryGetValue(entityId, out var replaced)) Unindex(replaced);
        _byEntityId[entityId] = entity;
        _byMap.GetOrAdd(entity.MapId, static _ => new ConcurrentDictionary<ushort, MonsterEntity>())[entityId] = entity;
        if (entity.Boss is not null) _bosses[entityId] = entity;
        _strategyByEntityId[entityId] = strategy;
        MonsterSpawned?.Invoke(entity);
        return entity;
    }

    public static bool HasBossLives(MonsterAType atype) =>
        atype is MonsterAType.BossMonster or MonsterAType.DoppelGanger
            or MonsterAType.NonresidentBossMonster or MonsterAType.LowHarconAttackBosMonster;

    public IMonsterStrategy? GetStrategy(ushort entityId) =>
        _strategyByEntityId.TryGetValue(entityId, out var s) ? s : null;

    private static long ResolveMaxHpWithOverride(MonsterParamEntry def, MonsterOverrideEntry? ovr)
    {
        if (ovr?.MaxHpLv is null) return ResolveMaxHp(def);

        return Math.Max(1L, ovr?.MaxHpLv ?? def.MaxHpLv);
    }

    public DamageResult ApplyDamage(ushort entityId, ushort attackerEntityId, long damage)
    {
        if (!_byEntityId.TryGetValue(entityId, out var mob))
            return DamageResult.NotFound;
        if (mob.IsDead)
            return DamageResult.AlreadyDead;

        var actual = mob.ApplyDamage(damage);
        if (actual <= 0)
            return DamageResult.AlreadyDead;

        if (_strategyByEntityId.TryGetValue(entityId, out var strategy))
        {
            strategy.OnDamaged(mob, attackerEntityId, actual);
        }

        MonsterDamaged?.Invoke(mob, attackerEntityId, actual);

        if (mob.IsDead)
        {
            mob.ClearAttackers();
            if (strategy is not null) strategy.OnDeath(mob, attackerEntityId);
            MonsterKilled?.Invoke(mob, attackerEntityId);
            return DamageResult.Killed;
        }
        return DamageResult.Damaged;
    }

    public void ReportKilled(MonsterEntity mob, ushort killerEntityId)
    {
        ArgumentNullException.ThrowIfNull(mob);
        if (_strategyByEntityId.TryGetValue(mob.EntityId, out var strategy)) strategy.OnDeath(mob, killerEntityId);
        MonsterKilled?.Invoke(mob, killerEntityId);
    }

    public bool Remove(ushort entityId)
    {
        if (!_byEntityId.TryRemove(entityId, out var removed)) return false;
        Unindex(removed);
        _strategyByEntityId.TryRemove(entityId, out _);
        MonsterRemoved?.Invoke(entityId);
        _idAllocator.Release(entityId);
        return true;
    }

    private void Unindex(MonsterEntity entity)
    {
        if (_byMap.TryGetValue(entity.MapId, out var onMap)) onMap.TryRemove(new KeyValuePair<ushort, MonsterEntity>(entity.EntityId, entity));
        _bosses.TryRemove(new KeyValuePair<ushort, MonsterEntity>(entity.EntityId, entity));
    }

    private static long ResolveMaxHp(MonsterParamEntry def)
    {
        return Math.Max(1L, def.MaxHpLv);
    }

    public static int ResolveMaxMp(MonsterParamEntry def)
    {
        return Math.Max(0, def.MaxMpLv);
    }

    private const int MaxDropCascadeDepth = 4;

    private void RollDropTableRecursive(MonsterEntity mob, int dropTableId, List<GroundItem> dropped, HashSet<int> visited, int depth)
    {
        if (depth >= MaxDropCascadeDepth) return;
        if (!visited.Add(dropTableId)) return;
        if (_dropCatalog is null) return;

        var dropTable = _dropCatalog.GetById(dropTableId);
        if (dropTable is null) return;

        foreach (var item in dropTable.Items)
        {
            if (_rng.NextDouble() > item.Rate) continue;
            var entityId = _idAllocator.NewId();
            var ground = new GroundItem
            {
                EntityId = entityId,
                MapId = mob.MapId,
                X = mob.DestinationX,
                Y = mob.DestinationY,
                ItemIndex = item.ItemId,
                Count = item.Count,
                DroppedByMobEntityId = mob.EntityId,
            };
            _groundItems[entityId] = ground;
            dropped.Add(ground);
        }

        foreach (var sub in dropTable.SubTables)
        {
            if (_rng.NextDouble() > sub.Rate) continue;
            RollDropTableRecursive(mob, sub.TableId, dropped, visited, depth + 1);
        }
    }
}

public enum DamageResult
{
    Damaged,
    Killed,
    NotFound,
    AlreadyDead,
}
