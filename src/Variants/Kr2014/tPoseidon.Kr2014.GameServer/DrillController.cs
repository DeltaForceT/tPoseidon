using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.Game.Drilling;
using tPoseidon.Core.Game.SoulSeed;
using tPoseidon.Core.Game.Monsters;
using tPoseidon.Core.Game.Warp;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Net;
using tPoseidon.Core.Net.Dialogs;
using tPoseidon.Core.Net.World;

internal sealed class DrillDig
{
    public required ushort X { get; init; }
    public required ushort Y { get; init; }
    public DateTimeOffset BeginsAt { get; set; }
    public (ushort X, ushort Y)? WalkEnd { get; set; }
    public bool Begun { get; set; }
    public ushort Token { get; set; }
    public DateTimeOffset StartedAt { get; set; }
}

internal sealed class DrillController
{
    private DrillTables _tables;
    private DropEventItems? _eventItems;
    private readonly IReadOnlyDictionary<ushort, ZoneGeometry> _geometry;
    private readonly IItemStore _items;
    private readonly IItemParamLookup _catalog;
    private readonly GroundItemField _groundItems;
    private readonly Func<ushort> _newEntityId;
    private readonly Func<ushort, Opcode, byte[], Task> _sendToMap;
    private readonly Func<InGameSessionState, Opcode, byte[], Task> _sendToScene;
    private readonly Func<InGameSessionState, Task> _disconnect;
    private readonly string _logTag;
    private readonly Random _rng = new();
    private readonly Dictionary<ushort, DrillField> _fields = new();
    private readonly Dictionary<ushort, DrillLoot?> _loot = new();
    private readonly object _lock = new();
    private readonly Func<TreasureMapTables> _treasureMaps;
    private readonly Func<FortuneTables> _fortune;
    private readonly Func<int, ushort, ushort, ushort, Task<bool>> _spawnMonster;
    private readonly Func<ushort, int> _mapOption;
    private readonly Func<ushort, int> _mapType;
    private readonly Func<ulong, int, Task<bool>> _shareExp;
    private readonly Func<ulong, Func<int, bool>> _questNeeds;

    public DrillController(
        DrillTables tables,
        IReadOnlyDictionary<ushort, ZoneGeometry> geometry,
        IItemStore items,
        IItemParamLookup catalog,
        GroundItemField groundItems,
        Func<ushort> newEntityId,
        Func<ushort, Opcode, byte[], Task> sendToMap,
        Func<InGameSessionState, Opcode, byte[], Task> sendToScene,
        Func<InGameSessionState, Task> disconnect,
        Func<TreasureMapTables> treasureMaps,
        Func<FortuneTables> fortune,
        Func<int, ushort, ushort, ushort, Task<bool>> spawnMonster,
        Func<ushort, int> mapOption,
        Func<ushort, int> mapType,
        Func<ulong, int, Task<bool>> shareExp,
        Func<ulong, Func<int, bool>> questNeeds,
        string logTag)
    {
        _questNeeds = questNeeds ?? throw new ArgumentNullException(nameof(questNeeds));
        _shareExp = shareExp ?? throw new ArgumentNullException(nameof(shareExp));
        _mapType = mapType ?? throw new ArgumentNullException(nameof(mapType));
        _mapOption = mapOption ?? throw new ArgumentNullException(nameof(mapOption));
        _spawnMonster = spawnMonster ?? throw new ArgumentNullException(nameof(spawnMonster));
        _fortune = fortune ?? throw new ArgumentNullException(nameof(fortune));
        _treasureMaps = treasureMaps ?? throw new ArgumentNullException(nameof(treasureMaps));
        _tables = tables ?? throw new ArgumentNullException(nameof(tables));
        _geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _groundItems = groundItems ?? throw new ArgumentNullException(nameof(groundItems));
        _newEntityId = newEntityId ?? throw new ArgumentNullException(nameof(newEntityId));
        _sendToMap = sendToMap ?? throw new ArgumentNullException(nameof(sendToMap));
        _sendToScene = sendToScene ?? throw new ArgumentNullException(nameof(sendToScene));
        _disconnect = disconnect ?? throw new ArgumentNullException(nameof(disconnect));
        _logTag = logTag ?? throw new ArgumentNullException(nameof(logTag));
    }

    public Func<InGameSessionState, int, Task>? SeedEvent { get; set; }

    public Func<tPoseidon.Core.Common.ZoneDrops>? ZoneDrops { get; init; }

    public Func<tPoseidon.Core.Common.ServerRates> Rates { get; init; } = tPoseidon.Core.Common.ServerRates.Default;

    public IReadOnlyDictionary<int, int> AutoDrillPets => Volatile.Read(ref _tables).AutoDrillPets;

    public void ReplaceAutoDrillPets(IReadOnlyDictionary<int, int> pets)
    {
        ArgumentNullException.ThrowIfNull(pets);
        Volatile.Write(ref _tables, _tables with { AutoDrillPets = pets });
    }

    public async Task BeginAutoAsync(InGameSessionState digger)
    {
        digger.AutoDrill = true;
        Console.WriteLine($"{_logTag} [AUTODRILL] Begin 0x{digger.PlayerEntityId:X4}");
        await _sendToMap(digger.MapId, Opcode.AUTO_DRILL_BEGIN, AutoDrillFrames.Player(digger.PlayerEntityId)).ConfigureAwait(false);
    }

    public async Task EndAutoAsync(InGameSessionState digger)
    {
        digger.AutoDrill = false;
        Console.WriteLine($"{_logTag} [AUTODRILL] End 0x{digger.PlayerEntityId:X4}");
        await _sendToMap(digger.MapId, Opcode.AUTO_DRILL_END, AutoDrillFrames.Player(digger.PlayerEntityId)).ConfigureAwait(false);
    }

    public Task CoolTimeAsync(InGameSessionState digger)
    {
        digger.AutoDrillCoolTimeAt = DateTimeOffset.UtcNow;
        return SendAsync(digger, Opcode.S2C_AUTO_DRILL_COOLTIME, Array.Empty<byte>());
    }

    public async Task AbortAutoAsync(InGameSessionState digger, ushort error)
    {
        Console.WriteLine($"{_logTag} [AUTODRILL] 0x{digger.PlayerEntityId:X4} error {error}");
        if (!digger.AutoDrill) return;
        digger.AutoDrill = false;
        await SendAsync(digger, Opcode.S2C_AUTO_DRILL_REFUSED, AutoDrillFrames.Refused(error)).ConfigureAwait(false);
        await _sendToMap(digger.MapId, Opcode.AUTO_DRILL_END, AutoDrillFrames.Player(digger.PlayerEntityId)).ConfigureAwait(false);
    }

    public IReadOnlyList<(Opcode Opcode, byte[] Payload, bool ToDiggerOnly)> StopAutoFrames(InGameSessionState digger)
    {
        if (!digger.AutoDrill) return Array.Empty<(Opcode, byte[], bool)>();
        digger.AutoDrill = false;
        Console.WriteLine($"{_logTag} [AUTODRILL] 0x{digger.PlayerEntityId:X4} mode ended");
        return
        [
            (Opcode.S2C_AUTO_DRILL_STOPPED, Array.Empty<byte>(), true),
            (Opcode.AUTO_DRILL_END, AutoDrillFrames.Player(digger.PlayerEntityId), false),
        ];
    }

    public IReadOnlyList<(ushort X, ushort Y)> DetectItems(ushort mapId, int centreX, int centreY, int radius, int deepest)
    {
        lock (_lock)
        {
            if (FieldOf(mapId) is not { } field) return Array.Empty<(ushort X, ushort Y)>();
            return ItemDetection.Scan(centreX, centreY, radius, deepest, field.IsOpenForDetection, field.LaidDepth);
        }
    }

    public Item? WornDrill(InGameSessionState digger)
    {
        if (digger.Character is not { } character) return null;
        return _items.FindBySlot(character.CharacterId, SlotKind.Equipment, EquipmentSlot.Drill);
    }

    public DrillParamEntry? DrillOf(Item? drill) =>
        drill is not null && _tables.Drills.TryGetValue(drill.ItemIndex, out var entry) ? entry : null;

    public async Task BeginAsync(InGameSessionState digger)
    {
        if (digger.Dig is not { Begun: false } dig) return;
        var cell = (X: ZoneGeometry.CellOf(dig.X), Y: ZoneGeometry.CellOf(dig.Y));
        if (ZoneGeometry.CellOf(digger.PlayerX) != cell.X || ZoneGeometry.CellOf(digger.PlayerY) != cell.Y)
        {
            await FinishAsync(digger, DrillResult.Stopped, DrillFrames.CurrentLife, 0).ConfigureAwait(false);
            return;
        }
        dig.Begun = true;
        var drill = WornDrill(digger);
        if (drill is null)
        {
            await FinishAsync(digger, DrillResult.Stopped, DrillFrames.CurrentLife, 0).ConfigureAwait(false);
            return;
        }
        var field = FieldOf(digger.MapId);
        var nature = field?.NatureAt(cell.X, cell.Y) ?? 0;
        var wornParameters = DrillOf(drill);
        if (wornParameters is not null)
        {
            if (digger.Crazy.Expired(DateTimeOffset.UtcNow)) digger.Crazy.End();
            if (digger.Crazy.Active)
            {
                await CrazyDigAsync(digger, drill, wornParameters, cell, field).ConfigureAwait(false);
                return;
            }
        }
        if (nature == DrillRules.NotDiggableNature)
        {
            await FinishAsync(digger, DrillResult.NotDiggable, DrillFrames.CurrentLife, 0).ConfigureAwait(false);
            return;
        }

        bool lucky;
        lock (_lock) lucky = _rng.Next(DrillRules.PercentRoll) < digger.PlayerDa + DrillRules.LuckBonus;
        if (digger.SurpriseSpot is { } diggingSpot && SurpriseSpotRules.IsOnSpot(diggingSpot, digger.MapId, digger.PlayerX, digger.PlayerY))
        {
            lucky = false;
            await SendAsync(digger, Opcode.S2C_SPOT_DIG, Array.Empty<byte>()).ConfigureAwait(false);
        }
        int? laid;
        lock (_lock) laid = field?.LaidDepth(cell.X, cell.Y);
        if (lucky && laid is null && digger.LastDigCell != cell && DrillOf(drill) is not null
            && _tables.Zones.TryGetValue(digger.MapId, out var zone) && digger.GainExpTotal is { } gainTotal)
        {
            await SendAllAsync(digger, gainTotal(DrillRules.StartExp(zone, digger.PlayerDa))).ConfigureAwait(false);
            if (wornParameters is not null) AddGauge(digger, wornParameters, CrazyDrillRules.StartPoint);
        }

        if (wornParameters is not null) digger.Crazy.Load(wornParameters);
        var invincible = digger.Skills.ContainsKey(DrillRules.InvincibleDrillSkill);
        lock (_lock) dig.Token = (ushort)(_rng.Next(ushort.MaxValue + 1) & DrillRules.TokenMask);
        dig.StartedAt = DateTimeOffset.UtcNow;
        digger.LastDigCell = cell;
        var spot = new DrillSpot(digger.PlayerX, digger.PlayerY, field?.MapDepth ?? 0, laid ?? 0, nature);
        await SendAsync(digger, Opcode.S2C_DRILL_SPOT, DrillFrames.Spot(digger.PlayerEntityId, spot, dig.Token, lucky, digger.Crazy.Percent())).ConfigureAwait(false);
        await _sendToMap(digger.MapId, Opcode.S2C_DRILL_SEEN, DrillFrames.SeenStart(digger.PlayerEntityId, spot, invincible)).ConfigureAwait(false);
        Console.WriteLine($"{_logTag} [drill] 0x{digger.PlayerEntityId:X4} digs at ({digger.PlayerX},{digger.PlayerY}) map {digger.MapId}: map depth {spot.MapDepth}, item depth {spot.LaidDepth}, nature {nature}, lucky {lucky}");
    }

    public async Task CancelAsync(InGameSessionState digger, ReadOnlyMemory<byte> payload)
    {
        if (digger.Dig is null) return;
        var drill = WornDrill(digger);
        if (drill is null)
        {
            await FinishAsync(digger, DrillResult.Stopped, 0, 0).ConfigureAwait(false);
            return;
        }
        var life = WearDrill(digger, drill, DrillFrames.CancelPresses(payload.Span));
        await FinishAsync(digger, DrillResult.Stopped, life, 0).ConfigureAwait(false);
    }

    public async Task EndAsync(InGameSessionState digger, ReadOnlyMemory<byte> payload)
    {
        if (digger.Dig is not { } dig)
        {
            await FinishAsync(digger, DrillResult.Nothing, DrillFrames.CurrentLife, 0).ConfigureAwait(false);
            return;
        }
        if (!DrillFrames.TryReadEnd(payload.Span, out var presses, out var depth, out var check))
        {
            Console.WriteLine($"{_logTag} [drill] 0x{digger.PlayerEntityId:X4} end: {payload.Length} bytes is not a dig result");
            await FinishAsync(digger, DrillResult.Nothing, DrillFrames.CurrentLife, 0).ConfigureAwait(false);
            return;
        }
        var drill = WornDrill(digger);
        if (drill is null || DrillOf(drill) is not { } parameters)
        {
            await FinishAsync(digger, DrillResult.Nothing, 0, 0).ConfigureAwait(false);
            return;
        }
        var field = FieldOf(digger.MapId);
        var mapDepth = field?.MapDepth ?? 0;
        if (DrillRules.Check(check, parameters, depth, presses) != dig.Token || !DrillRules.InRange(parameters, depth, presses, mapDepth))
        {
            Console.WriteLine($"{_logTag} [drill] 0x{digger.PlayerEntityId:X4} sent an invalid dig result (depth {depth}, presses {presses}, check 0x{check:X4}); disconnecting");
            digger.Dig = null;
            await _disconnect(digger).ConfigureAwait(false);
            return;
        }
        dig.Token = 0;
        digger.DigStatistics.AddDepth(depth);
        if (drill.Stack <= 0)
        {
            await FinishAsync(digger, DrillResult.WornOut, 0, 0).ConfigureAwait(false);
            return;
        }
        var cell = (X: ZoneGeometry.CellOf(dig.X), Y: ZoneGeometry.CellOf(dig.Y));
        var life = WearDrill(digger, drill, presses);
        if (await RandomSpotAsync(digger, parameters).ConfigureAwait(false))
        {
            await SendAsync(digger, Opcode.S2C_SPOT_DIG, Array.Empty<byte>()).ConfigureAwait(false);
            await FinishAsync(digger, DrillResult.Spot, life, 0).ConfigureAwait(false);
            return;
        }
        if (digger.SurpriseSpot is { IsTreasure: true } treasureSpot && SurpriseSpotRules.IsOnSpot(treasureSpot, digger.MapId, dig.X, dig.Y))
        {
            if (DrillRules.SpotOutOfReach(parameters, mapDepth))
            {
                await FinishAsync(digger, DrillResult.TooShallow, life, 0).ConfigureAwait(false);
                return;
            }
            digger.SurpriseSpot = null;
            if (_treasureMaps().Items.TryGetValue(treasureSpot.ItemId, out var treasureRow))
            {
                await PopTreasureAsync(digger, treasureRow, Opcode.S2C_SPOT_TREASURE, limitCount: false).ConfigureAwait(false);
            }
            await FinishAsync(digger, DrillResult.Spot, life, 0).ConfigureAwait(false);
            return;
        }
        if (digger.SurpriseSpot is { CreviceFound: false, IsTreasure: false } drilledSpot && SurpriseSpotRules.IsOnSpot(drilledSpot, digger.MapId, dig.X, dig.Y))
        {
            if (DrillRules.SpotOutOfReach(parameters, mapDepth))
            {
                await FinishAsync(digger, DrillResult.TooShallow, life, 0).ConfigureAwait(false);
                return;
            }
            drilledSpot.CreviceFound = true;
            await _sendToMap(digger.MapId, Opcode.SPOT_CREVICE, SpotFrame(digger.PlayerEntityId, SurpriseSpotRules.CreviceOpened)).ConfigureAwait(false);
            Console.WriteLine($"{_logTag} [spot] 0x{digger.PlayerEntityId:X4} found the crevice of treasure map {drilledSpot.ItemId}");
            await FinishAsync(digger, DrillResult.Spot, life, 0).ConfigureAwait(false);
            return;
        }

        int? laid;
        var rolled = 0;
        var questNeeds = QuestNeedsOf(digger);
        lock (_lock)
        {
            laid = field?.LaidDepth(cell.X, cell.Y);
            if (laid is not null && LootOf(digger.MapId) is var loot) rolled = DigUp(loot, digger.MapId, questNeeds);
        }
        var result = DrillRules.EndResult(laid, rolled, depth, mapDepth);
        if (CrazyDrillRules.EndPoint(laid, rolled, depth, mapDepth, result) is var gaugeKind and >= 0) AddGauge(digger, parameters, gaugeKind);
        var givesExp = DrillRules.GivesEndExp(laid, rolled, depth);
        if (result != DrillResult.Found)
        {
            await FinishAsync(digger, result, life, 0).ConfigureAwait(false);
            if (givesExp) await GrantEndExpAsync(digger, parameters, depth).ConfigureAwait(false);
            return;
        }

        var elapsed = (DateTimeOffset.UtcNow - dig.StartedAt).TotalMilliseconds;
        var minimum = DrillRules.MinimumMilliseconds(parameters, DrillRules.ItemDepth(laid!.Value), mapDepth);
        var tooFast = DrillRules.CutsOffForSpeed(elapsed, minimum, digger.AutoDrill);
        Console.WriteLine($"{_logTag} [drill] 0x{digger.PlayerEntityId:X4} find after {elapsed:F0} ms (minimum {minimum} ms, client minigame {(payload.Length >= 4 ? payload.Span[2] | payload.Span[3] << 8 : -1)} ms, auto {digger.AutoDrill})");
        if (tooFast)
        {
            Console.WriteLine($"{_logTag} [drill] 0x{digger.PlayerEntityId:X4} dug faster than possible: {elapsed:F0} ms of {minimum} ms (client minigame {(payload.Length >= 4 ? payload.Span[2] | payload.Span[3] << 8 : -1)} ms, presses {presses}, depth {depth}, auto {digger.AutoDrill})");
        }

        var count = _tables.Drills.TryGetValue(rolled, out var dugDrill) ? dugDrill.DrillLife : 1;
        int eventRoll;
        lock (_lock) eventRoll = DropEventItems.Roll(_rng);
        (rolled, count) = EventItems().DrillDrop(DateTime.Now, eventRoll, rolled, count);
        var placed = MonsterDropBatch.Items(
            new DropSource(digger.PlayerEntityId, 0, digger.MapId, digger.PlayerX, digger.PlayerY, digger.PlayerEntityId, DateTimeOffset.UtcNow, digger.InstanceKey),
            new[] { new RolledDrop(rolled, count) },
            _catalog,
            _newEntityId,
            _geometry.TryGetValue(digger.MapId, out var geometry) ? geometry : null,
            _rng);
        foreach (var item in placed)
        {
            _groundItems.Add(item);
            await _sendToScene(digger, Opcode.S2C_ITEM_DUG_UP, GroundItemFrames.DugUp(item, digger.PlayerX, digger.PlayerY)).ConfigureAwait(false);
        }
        digger.DigStatistics.AddFind();
        await FinishAsync(digger, DrillResult.Found, life, rolled).ConfigureAwait(false);
        if (digger.Stats is { } stats && stats.TmLevel < DrillRules.TmLevelCap && digger.GainSkillTmExp is { } gainTm)
        {
            await SendAllAsync(digger, gainTm(AutoDrillRules.FindTmExp(DrillRules.FindTmExp(stats.Level, depth, parameters.Grade), digger.AutoDrill))).ConfigureAwait(false);
        }
        lock (_lock) field!.Take(cell.X, cell.Y, _rng);
        await GrantEndExpAsync(digger, parameters, depth).ConfigureAwait(false);
        Console.WriteLine($"{_logTag} [drill] 0x{digger.PlayerEntityId:X4} dug up item {rolled} x{count} at depth {depth}; drill life {life}");
        if (tooFast) await _disconnect(digger).ConfigureAwait(false);
    }

    public async Task StopForSkillAsync(InGameSessionState digger)
    {
        if (DrillRules.SkillStopResult(digger.Dig is not null) is not { } result) return;
        await FinishAsync(digger, result, DrillFrames.CurrentLife, 0).ConfigureAwait(false);
    }

    private Func<int, bool> QuestNeedsOf(InGameSessionState digger) =>
        digger.Character is { } character ? _questNeeds(character.CharacterId) : _ => false;

    public async Task InterruptAsync(InGameSessionState digger)
    {
        if (digger.Dig is null) return;
        if (digger.Skills.ContainsKey(DrillRules.InvincibleDrillSkill)) return;
        await FinishAsync(digger, DrillResult.Interrupted, DrillFrames.CurrentLife, 0).ConfigureAwait(false);
        if (DrillOf(WornDrill(digger)) is { } hurtDrill) AddGauge(digger, hurtDrill, CrazyDrillRules.DamagePoint);
        foreach (var (opcode, payload, toDiggerOnly) in StopAutoFrames(digger))
        {
            if (toDiggerOnly) await SendAsync(digger, opcode, payload).ConfigureAwait(false);
            else await _sendToMap(digger.MapId, opcode, payload).ConfigureAwait(false);
        }
    }

    private void AddGauge(InGameSessionState digger, DrillParamEntry parameters, int kind)
    {
        var mayBuild = !digger.AutoDrill && (digger.Crazy.Couple || digger.Skills.ContainsKey(CrazyDrillRules.Skill));
        float? boiling = digger.Effects.Snapshot().FirstOrDefault(held => held.IsApplied && held.Kind.ActionId == tPoseidon.Core.Game.Skills.Effects.SkillEffectKinds.Boiling) is { } boil ? boil.Amount : null;
        var started = digger.Crazy.Add(parameters, CrazyDrillRules.Point(_tables.StressPoints, kind), mayBuild, boiling, MegaRatio(digger), DateTimeOffset.UtcNow);
        if (mayBuild) Console.WriteLine($"{_logTag} [crazy] 0x{digger.PlayerEntityId:X4} stress kind {kind}: gauge {digger.Crazy.Gauge:F2} of {digger.Crazy.GaugeMax:F0} ({digger.Crazy.Percent()}%)");
        if (started)
        {
            Console.WriteLine($"{_logTag} [crazy] 0x{digger.PlayerEntityId:X4} Crazy Drilling starts for {digger.Crazy.DurationMs} ms");
        }
    }

    private float MegaRatio(InGameSessionState digger) =>
        digger.Skills.TryGetValue(CrazyDrillRules.MegaSkill, out var level) && level > 0 && _tables.MegaCrazyRatios.TryGetValue(level, out var ratio) ? ratio : 0f;

    public async Task EquipmentChangedAsync(InGameSessionState digger)
    {
        if (WornDrill(digger) is not { } drill) return;
        if (!digger.Crazy.Equip(drill.ItemIndex)) return;
        var allowed = digger.Crazy.Couple || digger.Skills.ContainsKey(CrazyDrillRules.Skill);
        if (!allowed) return;
        digger.Crazy.ResetAll();
        if (DrillOf(drill) is { } changedParameters) digger.Crazy.Load(changedParameters);
        await SendCrazyAsync(digger, CrazyDrillRules.DrillChanged, 0).ConfigureAwait(false);
    }

    public async Task SetCoupleAsync(InGameSessionState player, bool on)
    {
        player.Crazy.Couple = on;
        await SendAsync(player, Opcode.S2C_COUPLE_CRAZY_DRILL, new[] { on ? (byte)1 : (byte)0 }).ConfigureAwait(false);
    }

    private Task SendCrazyAsync(InGameSessionState digger, byte code, int value) =>
        SendAsync(digger, Opcode.S2C_DRILL_RESULT, DrillFrames.Result(code, value, 0));

    private async Task SendCrazyAllAsync(InGameSessionState digger, byte code, int value)
    {
        await SendCrazyAsync(digger, code, value).ConfigureAwait(false);
        await _sendToMap(digger.MapId, Opcode.S2C_DRILL_SEEN_RESULT, DrillFrames.SeenResult(digger.PlayerEntityId, code)).ConfigureAwait(false);
    }

    public async Task CrazyTickAsync(InGameSessionState digger, DateTimeOffset now)
    {
        var meter = digger.Crazy;
        if (!meter.Active) return;
        if (meter.StartNoticePending)
        {
            meter.NoticeSent();
            if (SeedEvent is { } startedEvent) await startedEvent(digger, SoulSeedRules.CrazyDrillStartEvent).ConfigureAwait(false);
            await SendCrazyAllAsync(digger, CrazyDrillRules.Started, meter.DurationMs / CrazyDrillRules.MillisecondsPerSecond).ConfigureAwait(false);
        }
        if (meter.Expired(now))
        {
            meter.End();
            return;
        }
        if (CrazyDrillRules.MapTypesThatEndIt.Contains(_mapType(digger.MapId)))
        {
            meter.End();
            await SendCrazyAsync(digger, CrazyDrillRules.LeftByMap, 0).ConfigureAwait(false);
            return;
        }
        if (digger.Character is { } character
            && _items.FindBySlot(character.CharacterId, SlotKind.Equipment, EquipmentSlot.Pet) is { } pet
            && _tables.AutoDrillPets.ContainsKey(pet.ItemIndex))
        {
            meter.End();
            await SendCrazyAsync(digger, CrazyDrillRules.AutoPetWorn, 0).ConfigureAwait(false);
            return;
        }
        if (meter.DueNotice(now, out var seconds) is { } notice) await SendCrazyAsync(digger, notice, seconds).ConfigureAwait(false);
    }

    private async Task CrazyDigAsync(InGameSessionState digger, Item drill, DrillParamEntry parameters, (int X, int Y) cell, DrillField? field)
    {
        if (digger.AutoDrill)
        {
            digger.Dig = null;
            digger.Posture.Disturb();
            return;
        }
        if ((_mapOption(digger.MapId) & CrazyDrillRules.MapOptionNoCrazy) != 0)
        {
            await FinishAsync(digger, CrazyDrillRules.MapRefuses, DrillFrames.CurrentLife, 0).ConfigureAwait(false);
            return;
        }
        var now = DateTimeOffset.UtcNow;
        if (now < digger.Crazy.DigReadyAt)
        {
            await FinishAsync(digger, CrazyDrillRules.Cooldown, DrillFrames.CurrentLife, 0).ConfigureAwait(false);
            return;
        }
        digger.Crazy.DigReadyAt = now.AddMilliseconds(CrazyDrillRules.DigCooldownMilliseconds);
        var life = WearDrill(digger, drill, 1);
        if (life <= 0)
        {
            await FinishAsync(digger, DrillResult.WornOut, 0, 0).ConfigureAwait(false);
            return;
        }
        digger.DigStatistics.AddDepth(parameters.DigDepth);
        int? laid;
        var rolled = 0;
        var mapDepth = field?.MapDepth ?? 0;
        var questNeeds = QuestNeedsOf(digger);
        lock (_lock)
        {
            laid = field?.LaidDepth(cell.X, cell.Y);
            if (laid is not null && parameters.DigDepth >= mapDepth && LootOf(digger.MapId) is var loot) rolled = DigUp(loot, digger.MapId, questNeeds);
        }
        if (laid is null || rolled == 0)
        {
            await FinishAsync(digger, parameters.DigDepth < mapDepth && laid is not null ? DrillResult.TooShallow : CrazyDrillRules.Cooldown, life, 0).ConfigureAwait(false);
            return;
        }
        var count = _tables.Drills.TryGetValue(rolled, out var dugDrill) ? dugDrill.DrillLife : 1;
        var placed = MonsterDropBatch.Items(
            new DropSource(digger.PlayerEntityId, 0, digger.MapId, digger.PlayerX, digger.PlayerY, digger.PlayerEntityId, now, digger.InstanceKey),
            new[] { new RolledDrop(rolled, count) },
            _catalog,
            _newEntityId,
            _geometry.TryGetValue(digger.MapId, out var geometry) ? geometry : null,
            _rng);
        foreach (var item in placed)
        {
            _groundItems.Add(item);
            await _sendToScene(digger, Opcode.S2C_ITEM_DUG_UP, GroundItemFrames.DugUp(item, digger.PlayerX, digger.PlayerY)).ConfigureAwait(false);
        }
        digger.DigStatistics.AddFind();
        await FinishAsync(digger, CrazyDrillRules.Found, life, rolled).ConfigureAwait(false);
        if (digger.Stats is { } stats && stats.TmLevel < DrillRules.TmLevelCap && digger.GainSkillTmExp is { } gainTm)
        {
            await SendAllAsync(digger, gainTm(CrazyDrillRules.TmExp(stats.Level, parameters.Grade))).ConfigureAwait(false);
        }
        lock (_lock) field!.Take(cell.X, cell.Y, _rng);
        await GrantEndExpAsync(digger, parameters, CrazyDrillRules.ExpDepth).ConfigureAwait(false);
        Console.WriteLine($"{_logTag} [crazy] 0x{digger.PlayerEntityId:X4} crazy dig up item {rolled} x{count}; drill life {life}");
        var gmTool = digger.GameMasterAttribute && _catalog.GetById(drill.ItemIndex) is { } toolDefinition && (toolDefinition.ExtendedOptions & tPoseidon.Core.Game.Items.EquipmentRules.GmOnlyExtendedOption) != 0;
        await BangAsync(digger, cell, field!, gmTool).ConfigureAwait(false);
    }

    private async Task BangAsync(InGameSessionState digger, (int X, int Y) cell, DrillField field, bool gmTool)
    {
        double roll;
        lock (_lock) roll = _rng.NextDouble();
        if (!CrazyDrillRules.Bangs(roll, digger.Crazy.RatioBang)) return;
        IReadOnlyList<(int CellX, int CellY, int ItemId)>? burst;
        var questNeeds = QuestNeedsOf(digger);
        lock (_lock)
        {
            var loot = LootOf(digger.MapId);
            burst = loot is null ? null : CrazyDrillRules.Bang(cell.X, cell.Y, field.CellsX, field.CellsY,
                () => _rng.Next(CrazyDrillRules.BangWindow),
                (x, y) => field.LaidDepth(x, y) is not null,
                () => DigUp(loot, digger.MapId, questNeeds));
            if (burst is { Count: > 0 })
            {
                foreach (var hit in burst) field.Remove(hit.CellX, hit.CellY);
                field.Refill(_rng);
            }
        }
        if (burst is not { Count: > 0 }) return;
        var placed = MonsterDropBatch.Items(
            new DropSource(digger.PlayerEntityId, 0, digger.MapId, digger.PlayerX, digger.PlayerY, digger.PlayerEntityId, DateTimeOffset.UtcNow, digger.InstanceKey),
            burst.Select(hit => new RolledDrop(hit.ItemId, 1)).ToArray(),
            _catalog,
            _newEntityId,
            _geometry.TryGetValue(digger.MapId, out var geometry) ? geometry : null,
            _rng);
        var entries = new List<(FieldItem Item, ushort FromX, ushort FromY)>();
        for (var index = 0; index < placed.Count && index < burst.Count; index++)
        {
            _groundItems.Add(placed[index]);
            entries.Add((placed[index], (ushort)(burst[index].CellX * ZoneGeometry.CellSize), (ushort)(burst[index].CellY * ZoneGeometry.CellSize)));
        }
        if (gmTool) await _sendToScene(digger, Opcode.S2C_OP_04B6_TBD, GroundItemFrames.GameMasterBang(digger.PlayerEntityId, entries)).ConfigureAwait(false);
        else await _sendToScene(digger, Opcode.S2C_CRAZY_DRILL_BANG, GroundItemFrames.CrazyBang(digger.PlayerEntityId, entries, digger.Crazy.Couple)).ConfigureAwait(false);
        Console.WriteLine($"{_logTag} [crazy] 0x{digger.PlayerEntityId:X4} bang: {entries.Count} items");
    }

    private int WearDrill(InGameSessionState digger, Item drill, int presses)
    {
        var parameters = DrillOf(drill);
        var nature = 0;
        if (digger.Dig is { } dig && FieldOf(digger.MapId) is { } field)
        {
            lock (_lock) nature = field.NatureAt(ZoneGeometry.CellOf(dig.X), ZoneGeometry.CellOf(dig.Y));
        }
        var life = DrillRules.Wear(drill.Stack, presses, parameters?.GroundNature ?? 0, nature);
        if (life != drill.Stack) _items.SetStack(drill.ItemUid, (ushort)Math.Clamp(life, 0, ushort.MaxValue));
        return life;
    }

    private async Task GrantEndExpAsync(InGameSessionState digger, DrillParamEntry parameters, int depth)
    {
        if (digger.Stats is not { } stats || digger.GainHitExp is not { } gainExp) return;
        var amount = DrillRules.EndExp(_tables.GradeExpRates, parameters.Grade, depth, stats.Level);
        if (digger.Character is { } character && await _shareExp(character.CharacterId, amount).ConfigureAwait(false)) return;
        foreach (var (opcode, payload, audience) in gainExp(amount))
        {
            if (audience == SwingAudience.Everyone) await _sendToMap(digger.MapId, opcode, payload).ConfigureAwait(false);
            else await SendAsync(digger, opcode, payload).ConfigureAwait(false);
        }
    }

    public async Task ResumeSpotAsync(InGameSessionState owner, SurpriseSpot spot)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(spot);
        var remaining = spot.EndsAt - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero) return;
        lock (_lock) spot = SurpriseSpotRules.OnEnteringMap(spot, owner.MapId, () => PickSpotPoint(spot.Zone));
        owner.SurpriseSpot = spot;
        await SendAsync(owner, Opcode.S2C_SPOT_CREATED, SpotCreatedFrame(spot, remaining)).ConfigureAwait(false);
        Console.WriteLine($"{_logTag} [spot] 0x{owner.PlayerEntityId:X4} keeps the spot of treasure map {spot.ItemId} on map {spot.Zone} ({spot.X},{spot.Y}) through the warp: {(int)remaining.TotalSeconds} s left");
    }

    private static byte[] SpotCreatedFrame(SurpriseSpot spot, TimeSpan remaining)
    {
        var w = new PacketWriter(11);
        w.WriteByte(SurpriseSpotRules.Created);
        w.WriteUInt16(spot.Zone);
        w.WriteInt16(spot.X);
        w.WriteInt16(spot.Y);
        w.WriteUInt32((uint)remaining.TotalMilliseconds);
        return w.ToArray();
    }

    public async Task<bool> CreateTeleportSpotAsync(InGameSessionState owner, ItemParamEntry treasureMap)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(treasureMap);
        if (!_treasureMaps().Teleports.TryGetValue(treasureMap.Id, out var row) || row.TimeMinutes <= 0 || row.SpotMaps.Count == 0)
        {
            Console.WriteLine($"{_logTag} [spot] treasure map {treasureMap.Id}: no usable {TreasureMapTables.TeleportTable} row");
            await SendAsync(owner, Opcode.S2C_SPOT_CREATED, new[] { SurpriseSpotRules.Failed }).ConfigureAwait(false);
            return false;
        }
        return await PlaceSpotAsync(owner, treasureMap.Id, row.TimeMinutes, row.SpotMaps, treasure: false).ConfigureAwait(false);
    }

    public async Task<bool> CreateTreasureSpotAsync(InGameSessionState owner, ItemParamEntry treasureMap)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(treasureMap);
        if (!_treasureMaps().Items.TryGetValue(treasureMap.Id, out var row) || row.TimeMinutes <= 0 || row.SpotMaps.Count == 0)
        {
            Console.WriteLine($"{_logTag} [spot] treasure map {treasureMap.Id}: no usable {TreasureMapTables.ItemTable} row");
            await SendAsync(owner, Opcode.S2C_SPOT_CREATED, new[] { SurpriseSpotRules.Failed }).ConfigureAwait(false);
            return false;
        }
        return await PlaceSpotAsync(owner, treasureMap.Id, row.TimeMinutes, row.SpotMaps, treasure: true).ConfigureAwait(false);
    }

    private ZonePoint? PickSpotPoint(ushort zone)
    {
        if (!_geometry.TryGetValue(zone, out var geometry)) return null;
        var field = FieldOf(zone);
        return SurpriseSpotRules.PickPoint(
            SurpriseSpotRules.MonsterPoints(geometry),
            candidate => field is null || field.NatureAt(ZoneGeometry.CellOf(candidate.X), ZoneGeometry.CellOf(candidate.Y)) != DrillRules.NotDiggableNature,
            count => tPoseidon.Core.Game.KrRand.Scaled(_rng, 0, count));
    }

    private async Task<bool> PlaceSpotAsync(InGameSessionState owner, int itemId, int timeMinutes, IReadOnlyList<int> spotMaps, bool treasure)
    {
        ushort zone;
        ZonePoint? point;
        lock (_lock)
        {
            zone = (ushort)spotMaps[_rng.Next(spotMaps.Count)];
            point = PickSpotPoint(zone);
        }
        if (point is not { } spotPoint)
        {
            Console.WriteLine($"{_logTag} [spot] treasure map {itemId}: Failed Monster Point on map {zone}");
            await SendAsync(owner, Opcode.S2C_SPOT_CREATED, new[] { SurpriseSpotRules.Failed }).ConfigureAwait(false);
            return false;
        }
        var spot = new SurpriseSpot(itemId, zone, (short)spotPoint.X, (short)spotPoint.Y, DateTimeOffset.UtcNow + TimeSpan.FromMinutes(timeMinutes), treasure);
        owner.SurpriseSpot = spot;
        await SendAsync(owner, Opcode.S2C_SPOT_CREATED, SpotCreatedFrame(spot, TimeSpan.FromMinutes(timeMinutes))).ConfigureAwait(false);
        Console.WriteLine($"{_logTag} [spot] 0x{owner.PlayerEntityId:X4} treasure map {itemId}: {(treasure ? "treasure" : "crevice")} spot on map {zone} ({spot.X},{spot.Y}) for {timeMinutes} min");
        return true;
    }

    public async Task CreviceAnswerAsync(InGameSessionState owner, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (payload.Length < 2 || owner.SurpriseSpot is not { } spot || SurpriseSpotRules.HasExpired(spot, DateTimeOffset.UtcNow)) return;
        owner.SurpriseSpot = null;
        if (payload.Span[1] == 0)
        {
            await _sendToMap(owner.MapId, Opcode.S2C_SPOT_TELEPORT_RESULT, SpotFrame(owner.PlayerEntityId, SurpriseSpotRules.CreviceClosedAsDeclined)).ConfigureAwait(false);
            return;
        }
        TreasureTeleportDestination? destination = null;
        if (_treasureMaps().Teleports.TryGetValue(spot.ItemId, out var row))
        {
            lock (_lock) destination = SurpriseSpotRules.PickDestination(row, _rng.NextDouble);
        }
        if (destination is null || owner.RequestZoneChange is not { } requestZoneChange)
        {
            Console.WriteLine($"{_logTag} [spot] 0x{owner.PlayerEntityId:X4} crevice of treasure map {spot.ItemId} has no destination");
            return;
        }
        owner.ProtectedUntil = DateTimeOffset.UtcNow + SurpriseSpotRules.TeleportProtection;
        await _sendToMap(owner.MapId, Opcode.S2C_SPOT_TELEPORT_RESULT, SpotFrame(owner.PlayerEntityId, SurpriseSpotRules.CreviceUsed)).ConfigureAwait(false);
        Console.WriteLine($"{_logTag} [spot] 0x{owner.PlayerEntityId:X4} goes through the crevice to map {destination.ZoneId} point {destination.PointId}");
        _ = requestZoneChange(new ZoneChangeRequest(
            (ushort)destination.ZoneId, TeleportArrival.ChangeZoneType, destination.PointId == 0 ? null : destination.PointId, SurpriseSpotRules.TeleportDelay), ct);
    }

    public async Task SpotPositionAsync(InGameSessionState player, ReadOnlyMemory<byte> payload)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (payload.Length < sizeof(ushort) || System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(payload.Span) != SurpriseSpotRules.PositionRequestKey) return;
        var spot = player.SurpriseSpot is { } held && !SurpriseSpotRules.HasExpired(held, DateTimeOffset.UtcNow) ? held : null;
        await SendAsync(player, (Opcode)SurpriseSpotRules.PositionRequest, SurpriseSpotRules.PositionFrame(spot, player.PlayerX, player.PlayerY)).ConfigureAwait(false);
    }

    public async Task TickSpotAsync(InGameSessionState owner, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (owner.SurpriseSpot is not { } spot || !SurpriseSpotRules.HasExpired(spot, now)) return;
        owner.SurpriseSpot = null;
        await SendAsync(owner, Opcode.S2C_SPOT_LIFE_OVER, SurpriseSpotRules.LifeOverPayload()).ConfigureAwait(false);
        Console.WriteLine($"{_logTag} [spot] 0x{owner.PlayerEntityId:X4} treasure map {spot.ItemId} spot ran out");
    }

    private async Task<bool> RandomSpotAsync(InGameSessionState digger, DrillParamEntry drill)
    {
        if (digger.AutoDrill) return false;
        var tables = _treasureMaps();
        if (RandomSpot.RowFor(tables, digger.MapId) is not { } row) return false;
        RandomSpotRoll? roll;
        lock (_lock)
        {
            if (!RandomSpot.Triggers(Rates().ScaleSpotChance(RandomSpot.Chance(drill.RandomSpotRatio, tables.RandomSpotAddedRatio)), _rng.Next(RandomSpot.RandMax + 1))) return false;
            roll = RandomSpot.Choose(row, _rng.Next(RandomSpot.RandMax + 1));
        }
        if (roll is not { } chosen)
        {
            Console.WriteLine($"{_logTag} [spot] 0x{digger.PlayerEntityId:X4} random spot of region {row.RegionId}: Failed Spawning Monster by ratio error");
            return false;
        }
        Console.WriteLine($"{_logTag} [spot] 0x{digger.PlayerEntityId:X4} hit a random spot of region {row.RegionId} at ({digger.PlayerX},{digger.PlayerY}) map {digger.MapId}: {chosen.Kind} {chosen.Id}");
        if (chosen.Kind == RandomSpotKind.Monster)
        {
            if (!await _spawnMonster(chosen.Id, digger.MapId, digger.PlayerX, digger.PlayerY).ConfigureAwait(false))
            {
                Console.WriteLine($"{_logTag} [spot] random spot monster {chosen.Id} not spawned on map {digger.MapId}");
            }
            return true;
        }
        if (tables.Items.TryGetValue(chosen.Id, out var treasure))
        {
            await PopTreasureAsync(digger, treasure, Opcode.S2C_RANDOM_SPOT_TREASURE, limitCount: true).ConfigureAwait(false);
        }
        else
        {
            Console.WriteLine($"{_logTag} [spot] random spot treasure {chosen.Id} has no {TreasureMapTables.ItemTable} row");
        }
        return true;
    }

    private async Task PopTreasureAsync(InGameSessionState owner, TreasureItemEntry row, Opcode opcode, bool limitCount)
    {
        if (owner.Character is not { } character) return;
        var today = TreasureLoot.TodayValue(_fortune(), (int)character.Species, character.GenTime, DateTimeOffset.UtcNow);
        var lootCount = TreasureLoot.Count(row, today);
        if (limitCount && !RandomSpot.CountAllowed(lootCount))
        {
            Console.WriteLine($"{_logTag} [spot] treasure {row.ItemId}: count {lootCount} refused");
            return;
        }
        IReadOnlyList<(int ItemId, int Count)> picked;
        lock (_lock) picked = TreasureLoot.Pick(row, lootCount, _rng.NextDouble, () => _rng.Next(TreasureLoot.RandRange));
        var dropped = new List<FieldItem>(picked.Count);
        _geometry.TryGetValue(owner.MapId, out var geometry);
        IReadOnlyList<(ushort X, ushort Y)> positions;
        lock (_lock) positions = TreasureLoot.Scatter(geometry, owner.PlayerX, owner.PlayerY, picked.Count, _rng);
        var index = 0;
        foreach (var (itemId, count) in picked)
        {
            var (x, y) = positions[index++];
            var item = new FieldItem(_newEntityId(), owner.MapId, x, y, itemId, count,
                _catalog.GetById(itemId)?.ObjectClass ?? (byte)ItemParamEntry.StackableClass, false,
                owner.PlayerEntityId, owner.PlayerEntityId, DateTimeOffset.UtcNow)
            {
                InstanceKey = owner.InstanceKey,
            };
            _groundItems.Add(item);
            dropped.Add(item);
        }
        await _sendToScene(owner, opcode, GroundItemFrames.SpotTreasure(owner.PlayerEntityId, dropped)).ConfigureAwait(false);
        Console.WriteLine($"{_logTag} [spot] 0x{owner.PlayerEntityId:X4} dug treasure {row.ItemId}: {dropped.Count} items (today value {today})");
    }

    private static byte[] SpotFrame(ushort ownerId, byte flag)
    {
        var w = new PacketWriter(3);
        w.WriteUInt16(ownerId);
        w.WriteByte(flag);
        return w.ToArray();
    }

    private DropEventItems EventItems() => _eventItems ??= new DropEventItems(_tables.EventItems);

    private async Task FinishAsync(InGameSessionState digger, byte result, int life, int itemId)
    {
        digger.Dig = null;
        digger.Posture.Disturb();
        var reported = life == DrillFrames.CurrentLife ? WornDrill(digger)?.Stack ?? 0 : life;
        if (SeedEvent is { } seedEvent && SoulSeedRules.DrillFinishEvent(result) is { } finishEvent) await seedEvent(digger, finishEvent).ConfigureAwait(false);
        await SendAsync(digger, Opcode.S2C_DRILL_RESULT, DrillFrames.Result(result, reported, itemId)).ConfigureAwait(false);
        await _sendToMap(digger.MapId, Opcode.S2C_DRILL_SEEN_RESULT, DrillFrames.SeenResult(digger.PlayerEntityId, result)).ConfigureAwait(false);
    }

    private DrillField? FieldOf(ushort mapId)
    {
        lock (_lock)
        {
            if (_fields.TryGetValue(mapId, out var field)) return field;
            if (!_geometry.TryGetValue(mapId, out var geometry) || !_tables.Zones.TryGetValue(mapId, out var zone)) return null;
            field = new DrillField(geometry, zone, _tables.GroundNatures, _rng);
            _fields[mapId] = field;
            Console.WriteLine($"{_logTag} [drill] map {mapId}: {field.LaidCount} items laid on {field.DiggableCount} diggable tiles ({zone.ItemPercentage}%, depth {zone.MinItemDepth}..{zone.MaxItemDepth}), ground types {(geometry.HasGroundTypes ? "loaded" : "missing")}");
            return field;
        }
    }

    private int DigUp(DrillLoot? loot, ushort mapId, Func<int, bool> questNeeds) =>
        (ZoneDrops?.Invoke() ?? tPoseidon.Core.Common.ZoneDrops.Empty).Dig(mapId, () => loot?.Pop(questNeeds, _rng) ?? 0, DateTime.Now, _rng);

    private DrillLoot? LootOf(ushort mapId)
    {
        if (_loot.TryGetValue(mapId, out var loot)) return loot;
        loot = _tables.ZoneItems.TryGetValue(mapId, out var row) ? new DrillLoot(row, _tables.ItemTables, _tables.EventRateAdd) : null;
        _loot[mapId] = loot;
        return loot;
    }

    private async Task SendAllAsync(InGameSessionState digger, IEnumerable<(Opcode Opcode, byte[] Payload, SwingAudience Audience)> frames)
    {
        foreach (var (opcode, payload, audience) in frames)
        {
            if (audience == SwingAudience.Everyone) await _sendToMap(digger.MapId, opcode, payload).ConfigureAwait(false);
            else await SendAsync(digger, opcode, payload).ConfigureAwait(false);
        }
    }

    private async Task SendAllAsync(InGameSessionState digger, IEnumerable<(Opcode Opcode, byte[] Payload)> frames)
    {
        foreach (var (opcode, payload) in frames) await SendAsync(digger, opcode, payload).ConfigureAwait(false);
    }

    private Task SendAsync(InGameSessionState digger, Opcode opcode, byte[] payload)
    {
        byte randKey;
        lock (_lock) randKey = (byte)_rng.Next(1, 256);
        return digger.SendFrameAsync(opcode, payload, randKey, default);
    }
}
