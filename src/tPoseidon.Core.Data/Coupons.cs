namespace tPoseidon.Core.Data;

public enum CouponKind : byte
{
    TimeCapsule = 1,
    Slot = 2,
}

public sealed record AccountCoupons(int TimeCapsule, int Slot);

public static class CouponRules
{
    public const int MaxGrant = 1000;

    public static bool IsCount(int count) => count is >= 1 and <= MaxGrant;

    public static IReadOnlyList<CouponKind> All { get; } = [CouponKind.TimeCapsule, CouponKind.Slot];

    public static bool TryParse(string text, out CouponKind kind)
    {
        ArgumentNullException.ThrowIfNull(text);
        switch (text.Trim().ToLowerInvariant())
        {
            case "capsule":
            case "time-capsule":
            case "sleep":
                kind = CouponKind.TimeCapsule;
                return true;
            case "slot":
            case "slots":
                kind = CouponKind.Slot;
                return true;
            default:
                kind = default;
                return false;
        }
    }
}

public interface ICouponStore
{
    CouponKind? KindOf(int itemIndex);

    int Unused(uint accountId, CouponKind kind);

    void Grant(uint accountId, CouponKind kind, int count, long sellCode);

    int Take(uint accountId, CouponKind kind, int count);
}
