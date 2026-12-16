namespace tPoseidon.Core.Data;

public interface ISlotCouponStore
{
    int Unused(uint accountId);

    int Used(uint accountId);

    bool Consume(uint accountId);
}

public sealed class InMemorySlotCouponStore : ISlotCouponStore
{
    private readonly Dictionary<uint, (int Unused, int Used)> _accounts = new();

    public void Grant(uint accountId, int count)
    {
        lock (_accounts)
        {
            var (unused, used) = _accounts.GetValueOrDefault(accountId);
            _accounts[accountId] = (unused + count, used);
        }
    }

    public int Unused(uint accountId)
    {
        lock (_accounts) return _accounts.GetValueOrDefault(accountId).Unused;
    }

    public int Used(uint accountId)
    {
        lock (_accounts) return _accounts.GetValueOrDefault(accountId).Used;
    }

    public bool Consume(uint accountId)
    {
        lock (_accounts)
        {
            var (unused, used) = _accounts.GetValueOrDefault(accountId);
            if (unused <= 0) return false;
            _accounts[accountId] = (unused - 1, used + 1);
            return true;
        }
    }
}

public sealed class AccountSlotLimits
{
    private readonly ISlotCouponStore _coupons;
    private readonly int _baseLimit;

    public AccountSlotLimits(ISlotCouponStore coupons, int baseLimit)
    {
        _coupons = coupons ?? throw new ArgumentNullException(nameof(coupons));
        _baseLimit = CharacterSlotRules.IsValid(baseLimit) ? baseLimit : throw new ArgumentOutOfRangeException(nameof(baseLimit));
    }

    public int For(uint accountId) => Math.Min(CharacterSlotRules.Max, _baseLimit + _coupons.Used(accountId));
}
