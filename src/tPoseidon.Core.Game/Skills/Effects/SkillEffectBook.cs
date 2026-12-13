namespace tPoseidon.Core.Game.Skills.Effects;

public enum SkillEffectRemoval
{
    Replaced,
    Evicted,
}

public sealed record SkillEffectRegistration(IReadOnlyList<(SkillEffect Effect, SkillEffectRemoval Reason)> Removed, bool Registered = true);

public readonly record struct SkillEffectCaster(long Ap, long Hv, long Ma = 0, long Da = 0, long Ac = 0, long Lk = 0);

public sealed class SkillEffectBook
{
    public static readonly IReadOnlyDictionary<int, int> PlayerCapacities = new Dictionary<int, int>
    {
        [0] = 10, [1] = 5, [2] = 5, [3] = 5, [4] = 5, [7] = 5,
    };

    public static readonly IReadOnlyDictionary<int, int> MonsterCapacities = new Dictionary<int, int>
    {
        [0] = 10, [1] = 5, [2] = 5, [3] = 0, [4] = 1, [7] = 0,
    };

    private const int SixteenthDivisor = 16;
    private const double SenseDefenceShare = 0.74;
    private const double AcDownFloor = 49.0;
    private const double MarksmanshipDivisor = 20.0;
    private const double PercentDivisor = 100.0;
    private const double LowLifeWeight = 2.5;
    private const int MagicFloor = 0x31;
    private const double NonPlayerDivisor = 2.5;

    private readonly IReadOnlyDictionary<int, int> _capacities;
    private readonly List<SkillEffect> _effects = new();
    private readonly object _gate = new();
    private long _sequence;

    public SkillEffectBook(IReadOnlyDictionary<int, int> capacities)
    {
        _capacities = capacities ?? throw new ArgumentNullException(nameof(capacities));
    }

    public IReadOnlyList<SkillEffect> Snapshot()
    {
        lock (_gate) return _effects.ToArray();
    }

    public SkillEffectRegistration? Register(SkillEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        lock (_gate)
        {
            var removed = new List<(SkillEffect, SkillEffectRemoval)>();
            if (effect.EsClass < 0)
            {
                effect.Sequence = ++_sequence;
                _effects.Add(effect);
                return new SkillEffectRegistration(removed);
            }
            var group = GroupOf(effect.EsClass);
            var sameAction = _effects.FirstOrDefault(held => GroupOf(held.EsClass) == group && Replaces(held, effect, group));
            if (sameAction is not null)
            {
                _effects.Remove(sameAction);
                removed.Add((sameAction, SkillEffectRemoval.Replaced));
            }
            else if (_effects.Count(held => GroupOf(held.EsClass) == group) >= CapacityOf(group))
            {
                var oldest = _effects.Where(held => GroupOf(held.EsClass) == group).MinBy(held => held.Sequence);
                if (oldest is null) return null;
                _effects.Remove(oldest);
                removed.Add((oldest, SkillEffectRemoval.Evicted));
            }
            if (EffectEndRules.EndsRegistered(removed.Select(entry => entry.Item1), effect))
            {
                return new SkillEffectRegistration(removed, false);
            }
            effect.Sequence = ++_sequence;
            _effects.Add(effect);
            return new SkillEffectRegistration(removed);
        }
    }

    public bool Remove(SkillEffect effect)
    {
        lock (_gate) return _effects.Remove(effect);
    }

    public IReadOnlyList<SkillEffect> Clear()
    {
        lock (_gate)
        {
            var all = _effects.ToArray();
            _effects.Clear();
            return all;
        }
    }

    public static float SenseDefenceReduction(long casterSense, double ratio) => (float)(casterSense * ratio * SenseDefenceShare);

    public int[] Deltas(
        IReadOnlyList<int> bases, Func<ushort, SkillEffectCaster?> casterOf, bool ownerIsPlayer = true, IReadOnlyList<int>? bareBases = null,
        IReadOnlyList<int>? totals = null)
    {
        ArgumentNullException.ThrowIfNull(bases);
        ArgumentNullException.ThrowIfNull(casterOf);
        var accumulated = new float[SkillEffectKinds.StatCount];
        foreach (var effect in Snapshot())
        {
            if (!effect.IsApplied || effect.Pending || effect.StatsDelayed) continue;
            foreach (var (fixedStat, fixedField) in effect.FixedDeltas)
            {
                accumulated[fixedStat] += effect.ScalesWithBareBase ? EventSkills.PercentOfBare(fixedField, (bareBases ?? bases)[fixedStat]) : fixedField;
            }
            if (!effect.Kind.ChangesStat) continue;
            var stat = effect.Kind.Stat;
            accumulated[stat] = Apply(effect, (float)BaseOf(effect.Kind, stat, bases, bareBases, totals), accumulated[stat], casterOf, ownerIsPlayer, null, stat);
            if (effect.Kind.SecondStat is var second && second != SkillEffectKinds.NoStat)
            {
                accumulated[second] = Apply(effect, (float)BaseOf(effect.Kind, second, bases, bareBases, totals), accumulated[second], casterOf, ownerIsPlayer, effect.SecondAmount, second);
            }
            if (effect.Kind.ThirdStat is var third && third != SkillEffectKinds.NoStat)
            {
                accumulated[third] = Apply(effect, (float)BaseOf(effect.Kind, third, bases, bareBases, totals), accumulated[third], casterOf, ownerIsPlayer, effect.ThirdAmount, third);
            }
        }
        return accumulated.Select(value => (int)Math.Truncate(value)).ToArray();
    }

    private static int BaseOf(SkillEffectKind kind, int stat, IReadOnlyList<int> bases, IReadOnlyList<int>? bareBases, IReadOnlyList<int>? totals) =>
        totals is not null && kind.BaseIsTotal && stat == kind.Stat ? totals[stat]
        : bareBases is not null && kind.BareBaseStats.Contains(stat) ? bareBases[stat]
        : bases[stat];

    public static float Apply(
        SkillEffect effect, float statBase, float accumulated, Func<ushort, SkillEffectCaster?> casterOf, bool ownerIsPlayer = true,
        float? ratioOverride = null, int stat = SkillEffectKinds.NoStat)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(casterOf);
        double ratio = ratioOverride ?? (effect.Extra == 0f ? effect.Amount : effect.Amount + effect.Extra);
        switch (effect.Kind.Rule)
        {
            case SkillEffectRule.NoChange:
                return accumulated;
            case SkillEffectRule.RatioOfBase:
                return (float)(statBase * ratio + accumulated) + (stat == effect.Kind.Stat || stat == SkillEffectKinds.NoStat ? effect.Flat : 0f);
            case SkillEffectRule.Flat:
                return accumulated + (int)effect.Amount;
            case SkillEffectRule.BestPartyDefence:
                return accumulated + effect.Amount;
            case SkillEffectRule.DoubleBase:
                return MathF.Abs(statBase) + statBase;
            case SkillEffectRule.LowerByAmount:
                return accumulated - effect.Amount;
            case SkillEffectRule.AttackRatioMinusOne:
                return statBase > 0f ? (float)(statBase * ratio - statBase + accumulated) : accumulated;
            case SkillEffectRule.LowLifeAttack:
                return effect.Active ? (float)(statBase * (ratio - LowLifeWeight * effect.LifeRatio)) + accumulated : accumulated;
            case SkillEffectRule.FlatTwentieth:
                return (float)((int)effect.Amount / MarksmanshipDivisor + accumulated);
            case SkillEffectRule.OwnerDefence:
            {
                var reduction = (float)(statBase * ratio);
                return reduction > 0f ? accumulated - reduction : accumulated;
            }
        }
        if (casterOf(effect.CasterEntityId) is not { } caster) return accumulated;
        switch (effect.Kind.Rule)
        {
            case SkillEffectRule.CasterAttack:
                return (float)(accumulated - caster.Ap * ratio);
            case SkillEffectRule.CasterAttackSixteenthPlusFortyNine:
                return (float)(accumulated - (caster.Ap * ratio / SixteenthDivisor + AcDownFloor));
            case SkillEffectRule.CasterAttackSixteenth:
            {
                var reduction = (float)(caster.Ap * ratio / SixteenthDivisor);
                return reduction > 0f ? accumulated - reduction : accumulated;
            }
            case SkillEffectRule.CasterAvoidSixteenfold:
            {
                var reduction = (float)(caster.Hv * ratio * SixteenthDivisor);
                return reduction > 0f ? accumulated - reduction : accumulated;
            }
            case SkillEffectRule.CasterAvoid:
            {
                var reduction = (float)(caster.Hv * ratio);
                return reduction > 0f ? accumulated - reduction : accumulated;
            }
            case SkillEffectRule.CasterMagicHundredthAdded:
            {
                var increase = (float)(caster.Ma * ratio / PercentDivisor);
                return increase > 0f ? accumulated + increase : accumulated;
            }
            case SkillEffectRule.CasterMagicOverFortyNineSixteenfold:
            {
                var reduction = (float)((float)((caster.Ma - MagicFloor) << 4) * ratio);
                return reduction > 0f ? accumulated - reduction : accumulated;
            }
            case SkillEffectRule.CasterSenseDefence:
            {
                var reduction = SenseDefenceReduction(caster.Da, ratio);
                return reduction > 0f ? accumulated - reduction : accumulated;
            }
            case SkillEffectRule.CasterDig:
            {
                var reduction = ownerIsPlayer ? (float)(caster.Da * ratio) : (float)(caster.Da * ratio / NonPlayerDivisor);
                return reduction > 0f ? accumulated - reduction : accumulated;
            }
            case SkillEffectRule.CasterLuckDown:
            {
                if (stat == SkillEffectKinds.StatLk)
                {
                    var luckLoss = (float)caster.Lk * (float)ratio;
                    if (luckLoss <= 0f) luckLoss = 1f;
                    return accumulated - luckLoss;
                }
                if (stat == SkillEffectKinds.StatDp)
                {
                    var defenceLoss = (float)(int)(caster.Lk << 4) * (float)ratio;
                    return defenceLoss > 0f ? accumulated - defenceLoss : accumulated;
                }
                var loss = (double)(float)(caster.Lk * ratio);
                if (stat == SkillEffectKinds.StatHv && !ownerIsPlayer) loss *= SkillEffectKinds.MonsterAvoidShare;
                return loss > 0.0 ? (float)(accumulated - loss) : accumulated;
            }
            case SkillEffectRule.OwnerMagicSixteenfold:
            {
                var gain = (float)((float)((caster.Ma - MagicFloor) << 4) * ratio);
                return gain > 0f ? accumulated + gain : accumulated;
            }
            case SkillEffectRule.CasterAccuracy:
                return ownerIsPlayer
                    ? (float)(accumulated - caster.Ac * ratio)
                    : (float)(accumulated - caster.Ac * ratio / NonPlayerDivisor);
            default:
                throw new ArgumentOutOfRangeException(nameof(effect), effect.Kind.Rule, "Unknown skill effect rule.");
        }
    }

    public static float ProjectedDefence(int bestDefence, float percent) => (float)(bestDefence * percent / PercentDivisor);

    public static float AddedDefence(int bestShieldDefence, float percent, int ownShieldDefence) =>
        Math.Max(0f, ProjectedDefence(bestShieldDefence, percent) - ownShieldDefence);

    public static SkillEffectMode RollMode(float applyRatio, int resistPercent, Random rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        if (applyRatio == 0f) return SkillEffectMode.Applied;
        var chance = Math.Clamp((int)Math.Truncate(applyRatio * 100.0), 0, 100);
        if (rng.Next(100) >= chance) return SkillEffectMode.Failed;
        return rng.Next(100) < Math.Clamp(100 - resistPercent, 0, 100) ? SkillEffectMode.Applied : SkillEffectMode.Resisted;
    }

    public static bool AllowsCast(SkillEffectKind kind, float hpLimit, long hp, long maxHp)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (kind.HpLimitColumn is null) return true;
        return maxHp > 0 && hp <= maxHp * (double)hpLimit;
    }

    private int CapacityOf(int group) => _capacities.TryGetValue(group, out var capacity) ? capacity : 0;

    public const int ScrollGroup = 4;

    private static int GroupOf(sbyte esClass) => esClass is 5 or 6 ? ScrollGroup : esClass;

    private static bool Replaces(SkillEffect held, SkillEffect incoming, int group) =>
        group == ScrollGroup ? held.SkillId == incoming.SkillId : held.Kind.ActionId == incoming.Kind.ActionId;
}
