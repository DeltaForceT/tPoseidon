using tPoseidon.Core.Data;

namespace tPoseidon.Kr2014.Wire;

public static class SlotExpansionFrames
{
    public const ushort Request = 0x0814;
    public const ushort Added = 0x0815;
    public const ushort Refused = 0x0816;
    public const ushort CouponQuery = 0x0817;
    public const ushort Coupons = 0x0818;

    public const uint NoUser = 0x65;
    public const uint BuyCoupon = 0x66;
    public const uint InvalidCoupon = 0x67;
    public const uint FullSlot = 0x68;

    public static byte[] AddedPayload(int quota, int couponsLeft) =>
        new[] { (byte)quota, (byte)Math.Min(couponsLeft, byte.MaxValue) };
}

public sealed class SlotExpansionService
{
    private readonly ISlotCouponStore _coupons;
    private readonly AccountSlotLimits _limits;

    public SlotExpansionService(ISlotCouponStore coupons, AccountSlotLimits limits)
    {
        _coupons = coupons ?? throw new ArgumentNullException(nameof(coupons));
        _limits = limits ?? throw new ArgumentNullException(nameof(limits));
    }

    public TimeCapsuleReply CouponCount(uint accountId) =>
        new(SlotExpansionFrames.Coupons, TimeCapsuleFrames.CouponCountPayload(_coupons.Unused(accountId)));

    public TimeCapsuleReply Add(uint accountId, IEnumerable<int> usedSlots)
    {
        var used = usedSlots.ToList();
        var quota = CharacterSlotRules.Quota(_limits.For(accountId), used);
        if (quota >= CharacterSlotRules.Max)
        {
            return Refused(SlotExpansionFrames.FullSlot);
        }
        if (_coupons.Unused(accountId) == 0)
        {
            return Refused(SlotExpansionFrames.BuyCoupon);
        }
        if (!_coupons.Consume(accountId))
        {
            return Refused(SlotExpansionFrames.InvalidCoupon);
        }
        return new TimeCapsuleReply(SlotExpansionFrames.Added,
            SlotExpansionFrames.AddedPayload(CharacterSlotRules.Quota(_limits.For(accountId), used), _coupons.Unused(accountId)));
    }

    private static TimeCapsuleReply Refused(uint code) =>
        new(SlotExpansionFrames.Refused, TimeCapsuleFrames.RefusedPayload(code));
}
