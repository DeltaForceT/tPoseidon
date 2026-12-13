using tPoseidon.Core.Game.Stats;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Pets;

public readonly record struct PetUtterance(string Text, int Color);

public sealed class PetSpeechBook
{
    public const int RollRange = 1000;

    private readonly PetSpeechTables _tables;

    public PetSpeechBook(PetSpeechTables tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        _tables = tables;
    }

    public static PetSpeechBook Empty { get; } = new(PetSpeechTables.Empty);

    public static int SpeechTypeOf(int eventCode) => eventCode - 1;

    public PetUtterance? Pick(int chrType, int speechType, Func<int, int> nextBelow)
    {
        ArgumentNullException.ThrowIfNull(nextBelow);
        if (!_tables.Params.TryGetValue(chrType, out var param)) return null;
        if (!_tables.Tables.TryGetValue(param.Table, out var byType)) return null;
        if (!byType.TryGetValue(speechType, out var lines) || lines.Count < 1) return null;
        if (lines.Count == 1) return new PetUtterance(lines[0].Text, param.Color);
        var roll = nextBelow(RollRange);
        foreach (var line in lines)
        {
            if (roll < line.Threshold) return new PetUtterance(line.Text, param.Color);
        }
        return null;
    }
}

public sealed class PetSpeechState
{
    public const int ShortCooldownMs = 3000;
    public const int LongCooldownMs = 6000;
    public const byte IdleEvent = 1;
    public const byte OwnerEngagedEvent = 2;
    public const byte OwnerDiedEvent = 3;
    public const byte OwnerRanEvent = 4;
    public const byte EquippedEvent = 5;
    public const byte OwnerHitEvent = 6;
    public const byte OwnerLowLifeEvent = 7;
    public const double LowLifeRatio = 0.3;
    public const byte RunMoveType = 2;
    public const int RunHoldMs = 10000;
    public const int MutedZoneType = 0x0E;
    public const byte LevelUpEvent = 8;
    public const byte TmLevelUpEvent = 9;
    public const byte OwnerSatEvent = 0x0A;
    public const byte OwnerLayDownEvent = 0x0B;
    public const byte QuestCompleteEvent = 0x0F;
    public const byte QuestTimerEvent = 0x10;
    public const int QuestTimerWarningMs = 10000;
    public const byte MoneyPickupEvent = 0x0C;
    public const byte ItemPickupEvent = 0x0D;
    public const byte ItemDropEvent = 0x0E;
    public const byte DrillStartEvent = 0x11;
    public const byte NormalUniquePickupEvent = 0x14;
    public const byte AbsoluteUniquePickupEvent = 0x15;
    public const byte BossKillEvent = 0x16;
    public const byte GuardianSummonEvent = 0x17;
    public const byte RefineFailedEvent = 0x12;
    public const byte RefineDoneEvent = 0x13;

    public static byte EventForRefine(bool success) => success ? RefineDoneEvent : RefineFailedEvent;

    public static byte EventForPickup(byte uniqueKind) => uniqueKind switch
    {
        Items.UniqueItemKinds.Absolute => AbsoluteUniquePickupEvent,
        Items.UniqueItemKinds.Normal => NormalUniquePickupEvent,
        _ => ItemPickupEvent,
    };

    private static readonly int[] LongCooldownEvents = [6, 7];

    private int _pending;
    private byte _lastMoveType;
    private int _runHoldMs;
    private bool _engaged;
    private DateTimeOffset _observedAt;
    private bool _cooling;
    private int _coolingMs;
    private int _cooldownMs;
    private DateTimeOffset _tickedAt;

    public static bool LowLife(long hp, long maxHp) => hp <= maxHp * LowLifeRatio;

    public static bool MutedIn(int zoneType) => zoneType == MutedZoneType;

    public static byte? EventForPosture(byte postureCode) => postureCode switch
    {
        NaturalRecovery.SitAction => OwnerSatEvent,
        NaturalRecovery.LieAction => OwnerLayDownEvent,
        _ => null,
    };

    public void Raise(byte eventCode)
    {
        _cooldownMs = Array.IndexOf(LongCooldownEvents, (int)eventCode) >= 0 ? LongCooldownMs : ShortCooldownMs;
        if (eventCode == OwnerDiedEvent) Clear();
        if (!_cooling && _pending == 0) _pending = eventCode;
    }

    public void ObserveOwner(DateTimeOffset now, byte moveType, bool engaged)
    {
        var elapsedMs = _observedAt == default ? 0 : (int)Math.Max(0, (now - _observedAt).TotalMilliseconds);
        _observedAt = now;
        if (!_engaged)
        {
            if (moveType == RunMoveType && _lastMoveType != RunMoveType)
            {
                Raise(OwnerRanEvent);
                _lastMoveType = RunMoveType;
                _runHoldMs = RunHoldMs;
            }
            if (_runHoldMs < 1) _lastMoveType = moveType;
            else _runHoldMs -= elapsedMs;
        }
        if (engaged && !_engaged) Raise(OwnerEngagedEvent);
        _engaged = engaged;
    }

    public PetUtterance? Tick(DateTimeOffset now, PetSpeechBook book, int chrType, Func<int, int> nextBelow)
    {
        ArgumentNullException.ThrowIfNull(book);
        var elapsedMs = _tickedAt == default ? 0 : (int)Math.Max(0, (now - _tickedAt).TotalMilliseconds);
        _tickedAt = now;
        if (_cooling) _coolingMs += elapsedMs;
        if (_cooldownMs < _coolingMs) Clear();
        if (_pending == 0) return null;
        if (book.Pick(chrType, PetSpeechBook.SpeechTypeOf(_pending), nextBelow) is { } spoken)
        {
            _pending = 0;
            _cooling = true;
            return spoken;
        }
        Clear();
        return null;
    }

    private void Clear()
    {
        _cooling = false;
        _coolingMs = 0;
        _pending = 0;
    }
}
