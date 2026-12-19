namespace tPoseidon.Core.Data;

public enum MyShopCashRefusal : byte
{
    None = 0,
    NotKeptAsBalance = 1,
    UnknownAccount = 2,
    StoreFailed = 3,
    MasterUnavailable = 4,
    AmountOutOfRange = 5,
}

public readonly record struct MyShopCashOutcome(bool Done, long Balance, long Applied, MyShopCashRefusal Refusal)
{
    public static MyShopCashOutcome Refused(MyShopCashRefusal refusal) => new(false, 0, 0, refusal);
}

public interface IMyShopCash
{
    Task<MyShopCashOutcome> AdjustAsync(ulong charUid, uint accountId, long amount, string reason, CancellationToken ct);
}
