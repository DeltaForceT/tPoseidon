namespace tPoseidon.Core.Data;

public sealed record TradeSlot(ulong ItemUid, int ItemIndex, ushort Count);

public sealed record TradeOffer(ulong CharacterId, uint Money, IReadOnlyList<TradeSlot> Slots, long OwnMoney = 0);

public enum TradeChangeKind : byte
{
    StackChanged = 1,
    Removed = 3,
    Created = 4,
}

public sealed record TradeItemChange(TradeChangeKind Kind, byte ItemClass, int ItemIndex, ulong ItemUid, ushort Count, byte MixSlot);

public sealed record TradeSideResult(ulong CharacterId, uint Money, IReadOnlyList<TradeItemChange> Changes);

public sealed record TradeResult(int Error, TradeSideResult? First, TradeSideResult? Second)
{
    public bool Succeeded => Error == TradeRules.Ok;
}

public static class TradeRules
{
    public const int Ok = 0;
    public const int ItemMismatch = 1;
    public const int BagFull = 3;
    public const int MoneyOutOfRange = 4;
    public const int DuplicateItem = 0x0B;
    public const int StoreFailed = 0x0C;
    public const int SlotsPerSide = 6;
    public const uint MaxOfferedMoney = 1_000_000_000;
    public const uint OppositeMoneyCap = 2_100_000_000;
    public const uint MaxSettledMoney = 0x7FFFFFFE;
    public const byte CommonClass = 1;
    public const byte LastTradableClass = 3;
    public const byte UserTradeLog = 30;
    public const byte PlayerShopLog = 31;
    public const int MaxOpsPerList = 12;

    public static bool MoneySettles(long own, long given, long received) =>
        own - given + received is >= 0 and <= MaxSettledMoney;
}

public enum TradeOpKind : byte
{
    Update = 1,
    Insert = 2,
    Delete = 3,
}

public sealed record TradeOp(
    TradeOpKind Kind,
    byte ItemClass,
    int ItemIndex,
    ulong ItemUid,
    ushort Count,
    byte RefineType = 0,
    byte RefineLevel = 0,
    byte RefineState = 0,
    byte ItemSlot = 0);

public readonly record struct TradeMoney(uint Before, uint After)
{
    public bool Changes => Before != After;
}

public sealed record TradeApply(
    byte LogType,
    ulong FirstCharacterId,
    ulong SecondCharacterId,
    TradeMoney FirstMoney,
    TradeMoney SecondMoney,
    IReadOnlyList<TradeOp> FirstOps,
    IReadOnlyList<TradeOp> SecondOps);

public sealed record TradeApplied(int Error, IReadOnlyList<TradeOp> FirstOps, IReadOnlyList<TradeOp> SecondOps)
{
    public bool Succeeded => Error == TradeRules.Ok;
}

public sealed record TradePlan(int Error, TradeApply? Apply)
{
    public bool Succeeded => Error == TradeRules.Ok;
}

public interface ITradeStore
{
    TradeApplied Apply(TradeApply request);
}
