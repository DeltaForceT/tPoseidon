using tPoseidon.Core.Game.Progression;

namespace tPoseidon.Core.Game.Items;

public readonly record struct ExpBoostFactors(float ExpAdvantage, float ExpPenalty, float TmAdvantage, float TmPenalty)
{
    public static ExpBoostFactors None { get; } = new(1f, 1f, 1f, 0f);
}

public sealed record ExpPotionSlots(ExpBoostFactors Factors, float ExpSlot, float TmSlot);

public sealed class ExpPotion
{
    public const int WornSubType = 62;
    public const int DrinkEffect = 51;
    public const double RefreshMargin = 0.999995;
    public const double UseMargin = 0.0005;

    private volatile ExpPotionSlots _slots = new(ExpBoostFactors.None, 0f, 0f);

    public ExpPotionSlots Slots => _slots;

    public ExpBoostFactors Factors => _slots.Factors;

    public float ExpSlot => _slots.ExpSlot;

    public float TmSlot => _slots.TmSlot;

    public static float Use(float factor) => (float)(((double)factor - 1.0) + UseMargin);

    public static float Refresh(float factor) => (float)((double)factor - RefreshMargin);

    public void Apply(ExpBoostFactors? row)
    {
        var factors = row ?? _slots.Factors;
        _slots = new ExpPotionSlots(factors, Use(factors.ExpAdvantage), Use(factors.TmAdvantage));
    }

    public void Release(bool rowFound)
    {
        _slots = new ExpPotionSlots(rowFound ? ExpBoostFactors.None : _slots.Factors, 0f, 0f);
    }

    public void RefreshSlots()
    {
        var factors = _slots.Factors;
        _slots = new ExpPotionSlots(factors, Refresh(factors.ExpAdvantage), Refresh(factors.TmAdvantage));
    }

    public void Reset() => _slots = new ExpPotionSlots(ExpBoostFactors.None, 0f, 0f);

    public long ExpExtra(long baseGain) => MapEventRates.Extra(baseGain, _slots.ExpSlot);

    public long TmExtra(long baseGain) => MapEventRates.Extra(baseGain, _slots.TmSlot);
}
