namespace tPoseidon.Core.LibConfig;

public sealed record RecycleShopEntry(int RecycleType, int CouponCount, int CouponItemId, float ExchangeRatio = 0f)
{
    public const string TableName = "RecycleShop";
    public const string ExceptTableName = "RecycleExceptItem";
    public const string MyCampExceptTableName = "RecyExceptMCItem";
}
