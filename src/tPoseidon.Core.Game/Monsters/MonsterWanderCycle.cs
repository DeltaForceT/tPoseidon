using tPoseidon.Core.Data;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Monsters;

public abstract record MonsterWanderEvent(ushort EntityId);

public sealed record MonsterMoveStarted(ushort EntityId, ushort FromX, ushort FromY, ushort ToX, ushort ToY)
    : MonsterWanderEvent(EntityId);

public sealed record MonsterMoveRefused(ushort EntityId, ushort X, ushort Y) : MonsterWanderEvent(EntityId);

public sealed record MonsterArrived(ushort EntityId) : MonsterWanderEvent(EntityId);

public sealed record MonsterRelocated(ushort EntityId, ushort X, ushort Y) : MonsterWanderEvent(EntityId);

public sealed record MonsterSpeedChanged(ushort EntityId, float Speed) : MonsterWanderEvent(EntityId);

public sealed class MonsterWanderCycle
{
    public const int WaitMinMs = 3000;
    public const int WaitMaxMs = 6000;
    public const int RetryMinMs = 1000;
    public const int RetryMaxMs = 2000;
    public const int ArrivalNoticeDelayMs = 300;

    public const int StepMin = 60;
    public const int StepLimit = 250;
    public const int StepLimitInsideRegion = 350;
    public const int PortalClearance = 32;

    public const int MoveRatioPercent = 10;
    public const byte WalkMoveType = 1;

    public static readonly TimeSpan LongestCountedTick = TimeSpan.FromSeconds(1);

    private const int PercentScale = 100;
    private const int SignChoices = 2;
    private const double MillisecondsPerSecond = 1000.0;

    private readonly IMonsterParamLookup _catalog;
    private readonly Random _rng;
    private readonly object _gate = new();
    private readonly Dictionary<ushort, Slot> _slots = new();
    private readonly Dictionary<ushort, DateTimeOffset> _retreats = new();
    private PathScene? _paths;

    public MonsterWanderCycle(IMonsterParamLookup catalog, Random? rng = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        _catalog = catalog;
        _rng = rng ?? new Random();
    }

    public IReadOnlyList<MonsterWanderEvent> Tick(
        ZoneGeometry geometry,
        IReadOnlyCollection<MonsterEntity> monsters,
        IReadOnlyCollection<(int X, int Y)> players,
        DateTimeOffset now,
        IReadOnlyCollection<(int X, int Y)>? threats = null,
        PathScene? paths = null)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(monsters);
        ArgumentNullException.ThrowIfNull(players);
        if (monsters.Count == 0) return Array.Empty<MonsterWanderEvent>();

        var sectors = new SectorGrid(geometry);
        var watched = sectors.SectorsWatchedFrom(players);
        var events = new List<MonsterWanderEvent>();
        var fleeFrom = threats ?? players;

        lock (_gate)
        {
            foreach (var stale in _retreats.Where(request => (now - request.Value).TotalMilliseconds > MonsterRetreat.RequestLifetimeMs).Select(request => request.Key).ToArray())
            {
                _retreats.Remove(stale);
            }
            _paths = paths;
            foreach (var monster in monsters)
            {
                if (_retreats.ContainsKey(monster.EntityId))
                {
                    if (monster.IsDead)
                    {
                        _retreats.Remove(monster.EntityId);
                    }
                    else if (!monster.IsHeld(now))
                    {
                        _retreats.Remove(monster.EntityId);
                        Retreat(geometry, monster, now, events);
                        continue;
                    }
                }

                var runsAway = monster.Atype == MonsterAType.RunAwayMonster;
                var retreating = _slots.TryGetValue(monster.EntityId, out var current) && current.Retreating;
                if (monster.IsDead || (!runsAway && !retreating && monster.IsInCombat) || monster.IsHeld(now))
                {
                    Interrupt(monster, now);
                    continue;
                }

                if (!_slots.TryGetValue(monster.EntityId, out var slot))
                {
                    _slots[monster.EntityId] = new Slot { CountdownMs = WaitMinMs, LastTick = now };
                    continue;
                }

                var elapsed = now - slot.LastTick;
                if (elapsed > LongestCountedTick) elapsed = LongestCountedTick;
                slot.LastTick = now;

                if (slot.Moving)
                {
                    if (_catalog.GetById(monster.MonsterParamId) is { } movingDefinition
                        && ClientSpeed.Drawn(monster.WalkSpeedOf(movingDefinition.WalkSpeed)) != slot.PlannedSpeed)
                    {
                        slot.Moving = false;
                        if (slot.Fleeing && slot.FleeTarget is { } fleeTarget)
                        {
                            if (!StartRoute(geometry, monster, slot, now, events, fleeTarget.X, fleeTarget.Y)) Relocate(geometry, monster, slot, now, events, attempted: true);
                        }
                        else
                        {
                            StartMove(geometry, monster, slot, now, events);
                        }
                        continue;
                    }
                    while (slot.PendingLegs.Count > 0 && now >= slot.PendingLegs.Peek().At)
                    {
                        var leg = slot.PendingLegs.Dequeue();
                        events.Add(new MonsterMoveStarted(monster.EntityId, leg.FromX, leg.FromY, leg.ToX, leg.ToY));
                    }
                    if (now < slot.ArrivesAt) continue;
                    slot.Moving = false;
                    slot.Retreating = false;
                    events.Add(new MonsterArrived(monster.EntityId));
                    if (slot.Fleeing)
                    {
                        var (arrivedX, arrivedY) = monster.GetInterpolatedPosition(now);
                        if (NearestThreat(monster, arrivedX, arrivedY, fleeFrom) is { } stillThreatened)
                        {
                            slot.ThreatX = stillThreatened.X;
                            slot.ThreatY = stillThreatened.Y;
                            slot.FleeTimerMs = RunAwayFlee.FleeDelayMs;
                            continue;
                        }
                        slot.Fleeing = false;
                    }
                    slot.CountdownMs = _rng.Next(WaitMinMs, WaitMaxMs);
                    continue;
                }

                if (runsAway && slot.Fleeing)
                {
                    if (slot.FleeTimerMs == 0) continue;
                    slot.FleeTimerMs -= (int)elapsed.TotalMilliseconds;
                    if (slot.FleeTimerMs >= 1) continue;
                    slot.FleeTimerMs = 0;
                    Flee(geometry, monster, slot, now, events);
                    continue;
                }

                if (runsAway)
                {
                    slot.ScanMs += (int)elapsed.TotalMilliseconds;
                    if (slot.ScanMs >= RunAwayFlee.ScanIntervalMs)
                    {
                        slot.ScanMs = 0;
                        var (scanX, scanY) = monster.GetInterpolatedPosition(now);
                        if (NearestThreat(monster, scanX, scanY, fleeFrom) is { } threat)
                        {
                            slot.ThreatX = threat.X;
                            slot.ThreatY = threat.Y;
                            slot.FleeTimerMs = RunAwayFlee.FleeDelayMs;
                            slot.Fleeing = true;
                        }
                    }
                }

                var (monsterX, monsterY) = monster.GetInterpolatedPosition(now);
                var playerNear = watched.Contains(sectors.SectorOf(monsterX, monsterY));
                if (!playerNear && _rng.Next(PercentScale) >= MoveRatioPercent) continue;

                slot.CountdownMs -= (int)elapsed.TotalMilliseconds;
                if (slot.CountdownMs >= 1) continue;

                StartMove(geometry, monster, slot, now, events);
            }
        }
        return events;
    }

    public void RequestRetreat(ushort entityId, DateTimeOffset now)
    {
        lock (_gate)
        {
            _retreats[entityId] = now;
        }
    }

    public void Forget(ushort entityId)
    {
        lock (_gate)
        {
            _slots.Remove(entityId);
        }
    }

    private void Interrupt(MonsterEntity monster, DateTimeOffset now)
    {
        if (!_slots.Remove(monster.EntityId, out var slot)) return;
        if (!slot.Moving || monster.IsDead) return;

        var (x, y) = monster.GetInterpolatedPosition(now);
        monster.InitPosition(x, y);
    }

    private (int X, int Y)? NearestThreat(MonsterEntity monster, int monsterX, int monsterY, IReadOnlyCollection<(int X, int Y)> threats)
    {
        if (threats.Count == 0) return null;
        var range = RunAwayFlee.ViewRangeOf(_catalog.GetById(monster.MonsterParamId)?.AiViewRange ?? 0);
        var radiusSquared = (long)range * range;
        (int X, int Y)? best = null;
        var bestDistance = long.MaxValue;
        foreach (var threat in threats)
        {
            var dx = (long)threat.X - monsterX;
            var dy = (long)threat.Y - monsterY;
            var distance = dx * dx + dy * dy;
            if (distance > radiusSquared || distance >= bestDistance) continue;
            bestDistance = distance;
            best = threat;
        }
        return best;
    }

    private void Flee(ZoneGeometry geometry, MonsterEntity monster, Slot slot, DateTimeOffset now, List<MonsterWanderEvent> events)
    {
        var (fromX, fromY) = monster.GetInterpolatedPosition(now);
        var radius = RunAwayFlee.RetreatRadiusOf(_catalog.GetById(monster.MonsterParamId)?.AiRetreatArea ?? 0);
        var sector = RunAwayFlee.SectorOf(fromX, fromY, slot.ThreatX, slot.ThreatY, _rng);
        var destination = RunAwayFlee.Destination(
            RunAwayFlee.Candidates(sector, fromX, fromY, radius),
            (x, y) => RunAwayFlee.BlockedAt(geometry, x, y));
        if (destination is { } target)
        {
            slot.FleeTarget = target;
            if (StartRoute(geometry, monster, slot, now, events, target.X, target.Y)) return;
            Relocate(geometry, monster, slot, now, events, attempted: true);
            return;
        }
        Relocate(geometry, monster, slot, now, events, attempted: false);
    }

    private void Retreat(ZoneGeometry geometry, MonsterEntity monster, DateTimeOffset now, List<MonsterWanderEvent> events)
    {
        if (_slots.TryGetValue(monster.EntityId, out var held) && held.Moving)
        {
            var (stopX, stopY) = monster.GetInterpolatedPosition(now);
            monster.InitPosition(stopX, stopY);
        }
        var slot = new Slot { LastTick = now, Retreating = true };
        _slots[monster.EntityId] = slot;
        var (fromX, fromY) = monster.GetInterpolatedPosition(now);
        for (var attempt = 0; attempt < MonsterRetreat.MaxMoveTries; attempt++)
        {
            var (toX, toY) = MonsterRetreat.Destination(
                fromX, fromY, MonsterRetreat.StepDistance, (x, y) => MonsterRetreat.BlockedAt(geometry, x, y), _rng);
            if (StartRoute(geometry, monster, slot, now, events, toX, toY)) return;
            events.Add(new MonsterMoveRefused(monster.EntityId, fromX, fromY));
        }
        slot.Retreating = false;
        slot.CountdownMs = _rng.Next(MonsterRetreat.WaitMinMs, MonsterRetreat.WaitMaxMs);
    }

    private void Relocate(ZoneGeometry geometry, MonsterEntity monster, Slot slot, DateTimeOffset now, List<MonsterWanderEvent> events, bool attempted)
    {
        if (attempted)
        {
            var (stopX, stopY) = monster.GetInterpolatedPosition(now);
            events.Add(new MonsterMoveRefused(monster.EntityId, (ushort)stopX, (ushort)stopY));
        }
        var (x, y) = new ZoneSpawnPoints(geometry).Pick(0, _rng);
        monster.InitPosition(x, y);
        events.Add(new MonsterRelocated(monster.EntityId, x, y));
        slot.Fleeing = false;
        slot.FleeTarget = null;
        slot.Moving = false;
    }

    private void StartMove(
        ZoneGeometry geometry,
        MonsterEntity monster,
        Slot slot,
        DateTimeOffset now,
        List<MonsterWanderEvent> events)
    {
        slot.Fleeing = false;
        slot.FleeTarget = null;
        var (fromX, fromY) = monster.GetInterpolatedPosition(now);
        var (toX, toY) = ChooseDestination(geometry, monster, fromX, fromY);
        if (!StartRoute(geometry, monster, slot, now, events, toX, toY))
        {
            slot.CountdownMs = _rng.Next(RetryMinMs, RetryMaxMs);
            events.Add(new MonsterMoveRefused(monster.EntityId, fromX, fromY));
        }
    }

    private bool StartRoute(
        ZoneGeometry geometry,
        MonsterEntity monster,
        Slot slot,
        DateTimeOffset now,
        List<MonsterWanderEvent> events,
        int toX,
        int toY)
    {
        var (fromX, fromY) = monster.GetInterpolatedPosition(now);

        var definition = _catalog.GetById(monster.MonsterParamId);
        var mover = _paths?.Mover(PathMoverKind.Monster, monster.EntityId, monster.MonsterParamId);
        var route = definition is null || definition.WalkSpeed <= 0 || definition.RunSpeed <= 0
            ? null
            : mover is null ? WanderRoute.Find(geometry, fromX, fromY, toX, toY) : WanderRoute.Find(mover, fromX, fromY, toX, toY);

        if (route is null || definition is null) return false;

        var walkSpeed = ClientSpeed.Drawn(monster.WalkSpeedOf(definition.WalkSpeed));
        if (walkSpeed <= 0f || monster.RunSpeedOf(definition.RunSpeed) <= 0f) return true;
        var travelMs = (int)Math.Ceiling(route.Length / walkSpeed * MillisecondsPerSecond);
        monster.MoveAlong(route.Points, now, travelMs);

        if (monster.TakeOrder(WalkMoveType, walkSpeed))
        {
            events.Add(new MonsterSpeedChanged(monster.EntityId, walkSpeed));
        }
        slot.Moving = true;
        slot.PlannedSpeed = walkSpeed;
        slot.ArrivesAt = now + TimeSpan.FromMilliseconds(travelMs + ArrivalNoticeDelayMs);
        slot.PendingLegs.Clear();
        var legs = mover is null ? WanderRoute.Legs(geometry, fromX, fromY, route.Points) : WanderRoute.Legs(mover, fromX, fromY, route.Points);
        for (var i = 0; i < legs.Count; i++)
        {
            var leg = legs[i];
            var started = new MonsterMoveStarted(monster.EntityId, (ushort)leg.FromX, (ushort)leg.FromY, (ushort)leg.ToX, (ushort)leg.ToY);
            if (i == 0) events.Add(started);
            else
            {
                var at = now + TimeSpan.FromMilliseconds(Math.Ceiling(leg.StartDistance / walkSpeed * MillisecondsPerSecond));
                slot.PendingLegs.Enqueue(new PendingLeg(at, started.FromX, started.FromY, started.ToX, started.ToY));
            }
        }
        return true;
    }

    private (int X, int Y) ChooseDestination(ZoneGeometry geometry, MonsterEntity monster, int fromX, int fromY)
    {
        var region = geometry.FindRegion(ZoneGeometry.RegionTypeMonsterMovement, monster.RegionId);
        var insideRegion = region is { } found && found.X1 != found.X2 && found.Y1 != found.Y2;
        var limit = insideRegion ? StepLimitInsideRegion : StepLimit;

        var stepY = _rng.Next(StepMin, limit);
        var stepX = _rng.Next(StepMin, limit);
        if (_rng.Next(SignChoices) != 0) stepX = -stepX;
        if (_rng.Next(SignChoices) != 0) stepY = -stepY;

        var x = fromX + stepX;
        var y = fromY + stepY;
        if (geometry.OverlapsRegionOfType(
                ZoneGeometry.RegionTypePortal,
                x - PortalClearance,
                y - PortalClearance,
                x + PortalClearance,
                y + PortalClearance))
        {
            x = fromX - stepX;
            y = fromY - stepY;
        }

        return insideRegion
            ? (Confine(x, region!.Value.X1, region.Value.X2), Confine(y, region.Value.Y1, region.Value.Y2))
            : (Confine(x, geometry.MinX, geometry.MaxX), Confine(y, geometry.MinY, geometry.MaxY));
    }

    private static int Confine(int value, int low, int high)
    {
        if (value < low) return low;
        if (high < value) return high;
        return value;
    }

    private sealed class Slot
    {
        public int CountdownMs;
        public DateTimeOffset LastTick;
        public bool Moving;
        public bool Fleeing;
        public bool Retreating;
        public int ScanMs;
        public int FleeTimerMs;
        public int ThreatX;
        public int ThreatY;
        public (int X, int Y)? FleeTarget;
        public float PlannedSpeed;
        public DateTimeOffset ArrivesAt;
        public Queue<PendingLeg> PendingLegs { get; } = new();
    }

    private readonly record struct PendingLeg(DateTimeOffset At, ushort FromX, ushort FromY, ushort ToX, ushort ToY);
}
