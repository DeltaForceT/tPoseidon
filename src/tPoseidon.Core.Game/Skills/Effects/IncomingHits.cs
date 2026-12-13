using tPoseidon.Core.Common;
namespace tPoseidon.Core.Game.Skills.Effects;

public sealed record IncomingHit(long Damage, int Type, int Kind, int Element, uint Flags, ushort Extra = 0, int KindBits = 0);

public sealed record HitReflection(long Damage, int Type, int Kind, int Element, uint Flags);

public sealed record KnightShare(SkillEffect Effect, long Damage, int Type, int Kind, int Element);

public sealed record CounterStrike(SkillEffect Effect, long Power, float Coefficient, long MagicLoss, int Element);

public sealed record HitInterception(
    IncomingHit Hit,
    IReadOnlyList<SkillEffect> ShieldsTouched,
    IReadOnlyList<HitReflection> Reflections,
    IReadOnlyList<CounterStrike> Counters,
    IReadOnlyList<KnightShare>? KnightShares = null);

public readonly record struct HitDefender(ushort EntityId, long Ma, long Ac, long Lk, long Hv, bool IsMonster = false);

public static class IncomingHits
{
    public const int BasicAttackType = 4;
    public const int OtherType = 1;
    public const int PhysicalType = 2;
    public const int MagicType = 3;
    public const int ItemType = 5;

    public const int KindMiss = 1;
    public const int KindGuarded = 2;
    public const int KindBlockedByGuard = 6;
    public const int KindCounter = 7;
    public const int KindAbsorbed = 8;
    public const int KindUntouchable = 9;
    public const int KindUntouchableOther = 10;

    public const uint FlagUntouched = 0x200;

    public const uint FlagReflected = 0x01;
    public const uint FlagReduced = 0x02;
    public const uint FlagBarrier = 0x04;
    public const uint FlagWaterCounter = 0x08;
    public const uint FlagElectricCounter = 0x10;
    public const uint FlagFireCounter = 0x20;
    public const uint FlagEarthCounter = 0x40;
    public const uint FlagWindCounter = 0x80;
    public const uint CounterFlags = FlagWaterCounter | FlagElectricCounter | FlagFireCounter | FlagEarthCounter | FlagWindCounter;
    public const uint FlagGhostReturned = 0x100;
    public const uint FlagUnabsorbable = 0x1000;
    public const uint FlagUnabsorbableOther = 0x2000;
    public const uint FlagMultiHit = 0x8000;
    public const int BuffCancelFlag = 0x4000;

    private const double HalfShare = 0.5;
    private const double HardenShare = 0.5;
    private const double ReflectAvoidScale = 100.0;
    private const double ReflectFloor = 0.3;
    private const double ReflectCap = 0.8;
    private const int BarrierMagicFloor = 49;
    private const double BarrierPercent = 0.01;
    private const double BarrierCap = 0.5;
    private const double ReductionFloor = 20.0;
    private const double ReductionDivisor = 3.0;
    private const float ReductionPercent = 100.0f;
    private const float ReductionCap = 0.5f;
    private const double CounterShare = 0.5;

    public static bool HalvedByHarden(IncomingHit hit) => hit.Flags == 0 && hit.Type is BasicAttackType or 0;

    public static long HardenedDamage(long damage) => (long)(damage * HardenShare);

    public static HitInterception Intercept(
        IncomingHit hit, IEnumerable<SkillEffect> effects, HitDefender owner, Func<ushort, long> casterHv, Func<ushort, bool>? knightPresent = null)
    {
        ArgumentNullException.ThrowIfNull(hit);
        ArgumentNullException.ThrowIfNull(effects);
        ArgumentNullException.ThrowIfNull(casterHv);
        var shields = new List<SkillEffect>();
        var reflections = new List<HitReflection>();
        var counters = new List<CounterStrike>();
        var knightShares = new List<KnightShare>();
        var held = effects as IReadOnlyCollection<SkillEffect> ?? effects.ToList();
        if (held.Any(effect => effect.IsApplied && effect.Kind.Untouchable && !effect.OpeningStrikePending))
        {
            return new HitInterception(hit with { Damage = 0, Kind = KindMiss, Flags = hit.Flags | FlagUntouched }, shields, reflections, counters, knightShares);
        }
        foreach (var effect in held)
        {
            if (!effect.IsApplied) continue;
            var kind = effect.Kind;
            if (kind.EndsWhenOwnerHit)
            {
                effect.EndNow();
                continue;
            }
            if (kind.GuardsHits && effect.Charges > 0)
            {
                if ((hit.Flags & FlagMultiHit) != 0)
                {
                    effect.Charges = effect.Charges <= hit.Extra ? 0 : effect.Charges - hit.Extra;
                    if (owner.IsMonster)
                    {
                        if (effect.Charges <= 0) effect.EndNow();
                        continue;
                    }
                }
                else if (hit.Kind is KindMiss or KindGuarded || !owner.IsMonster && (hit.Damage == 0 || hit.Type is MagicType or OtherType || Unabsorbable(hit)))
                {
                    continue;
                }
                else
                {
                    effect.Charges--;
                }
                if (effect.Charges <= 0)
                {
                    effect.Charges = 0;
                    effect.EndNow();
                }
                hit = hit with { Damage = 0, Kind = KindBlockedByGuard, Extra = WireLimits.UInt16Field(effect.Charges) };
                continue;
            }
            if (kind.AbsorbsHits && effect.Charges > 0)
            {
                if (hit.Damage == 0 || hit.Kind is KindMiss or KindGuarded or KindUntouchable || Unabsorbable(hit)) continue;
                var left = effect.Charges - hit.Damage;
                if (left < 1)
                {
                    hit = hit with { Damage = Math.Abs(left) };
                    effect.Charges = 0;
                    effect.EndNow();
                }
                else
                {
                    effect.Charges = left;
                    hit = hit with { Damage = 0, Kind = KindAbsorbed };
                }
                shields.Add(effect);
                continue;
            }
            if (kind.SharesHits && effect.CasterEntityId != owner.EntityId)
            {
                if (hit.Flags == 0 && hit.Damage > 0 && (knightPresent?.Invoke(effect.CasterEntityId) ?? true))
                {
                    var kept = WireLimits.Saturate(hit.Damage * HalfShare);
                    knightShares.Add(new KnightShare(effect, WireLimits.Saturate(kept * (double)effect.Amount), hit.Type, hit.Kind | hit.KindBits, hit.Element));
                    hit = hit with { Damage = kept };
                }
                continue;
            }
            if (kind.ReducesSkillHits)
            {
                if (Unabsorbable(hit)) continue;
                if ((hit.Flags & FlagReduced) == 0)
                {
                    if (hit.Type is not (BasicAttackType or ItemType))
                    {
                        var reduction = SkinReduction(hit.Damage, casterHv(effect.CasterEntityId), effect.Amount);
                        if (reduction > 0) hit = hit with { Damage = hit.Damage - reduction };
                    }
                    hit = hit with { Flags = hit.Flags | FlagReduced };
                }
                continue;
            }
            if (kind.HalvesHits)
            {
                if (HalvedByHarden(hit))
                {
                    hit = hit with { Damage = HardenedDamage(hit.Damage), Flags = FlagReflected };
                }
                continue;
            }
            if (kind.ReflectsMagic)
            {
                if ((hit.Flags & FlagReflected) == 0 && hit.Type is OtherType or MagicType)
                {
                    var reflected = MirrorShare(hit.Damage, owner.Hv, effect.Amount);
                    hit = hit with { Damage = hit.Damage - reflected };
                    reflections.Add(new HitReflection(reflected, hit.Type, hit.Kind, hit.Element, hit.Flags | FlagReflected));
                }
                continue;
            }
            if (kind.ReflectColumn is { } reflectColumn)
            {
                if (hit.Kind is KindUntouchable or KindUntouchableOther) continue;
                if ((hit.Flags & FlagBarrier) == 0 && hit.Type is PhysicalType or BasicAttackType or 0)
                {
                    var reflected = BarrierShare(hit.Damage, owner.Ma, effect.Action?.Value(reflectColumn) ?? 0f);
                    if (!Unabsorbable(hit)) hit = hit with { Damage = hit.Damage - reflected };
                    if (reflected > 0) reflections.Add(new HitReflection(reflected, hit.Type, hit.Kind, hit.Element, hit.Flags | FlagBarrier));
                    hit = hit with { Flags = hit.Flags | FlagBarrier };
                }
                continue;
            }
            var counterFlag = CounterFlagOf(kind.CounterElement);
            if (counterFlag != 0 && (hit.Flags & counterFlag) == 0)
            {
                counters.Add(new CounterStrike(
                    effect,
                    WireLimits.Saturate((effect.Amount + effect.ElementAttack) * CounterShare),
                    effect.Action?.Value(SkillEffectKinds.ApplyRatioColumn) ?? 0f,
                    owner.Ma - (owner.Ac + owner.Lk),
                    kind.CounterElement));
            }
        }
        if (!owner.IsMonster && (hit.Element & SkillActions.DarkElement) != 0 && (hit.Flags & FlagGhostReturned) == 0)
        {
            foreach (var effect in held)
            {
                if (!effect.IsApplied || !effect.Kind.ReturnsDarkHits || effect.Action is not { } ghostRow) continue;
                counters.Add(new CounterStrike(
                    effect,
                    ghostRow.Amount(ObjectEffects.FieldPowerColumn) ?? 0,
                    ghostRow.Value(ObjectEffects.GhostRatioColumn) ?? 0f,
                    MonsterSkills.MagicLoss,
                    SkillActions.DarkElement));
            }
        }
        return new HitInterception(hit, shields, reflections, counters, knightShares);
    }

    public static uint CounterFlagOf(int element) => element switch
    {
        SkillActions.WaterElement => FlagWaterCounter,
        SkillActions.ElectricElement => FlagElectricCounter,
        SkillActions.FireElement => FlagFireCounter,
        SkillActions.EarthElement => FlagEarthCounter,
        SkillActions.WindElement => FlagWindCounter,
        _ => 0,
    };

    public static bool IsCounterHit(uint flags) => flags is FlagWaterCounter or FlagElectricCounter or FlagFireCounter or FlagEarthCounter or FlagWindCounter;

    public static long SkinReduction(long damage, long casterHv, float ratio)
    {
        var points = WireLimits.Saturate((casterHv * (double)ratio + ReductionFloor) / ReductionDivisor);
        var share = Math.Min(ReductionCap, points / ReductionPercent);
        return WireLimits.Saturate(damage * (double)share);
    }

    public static long MirrorShare(long damage, long ownerHv, float ratio)
    {
        var share = Math.Min(ReflectCap, (ownerHv / ReflectAvoidScale + ReflectFloor) * ratio);
        return WireLimits.Saturate(damage * share);
    }

    public static long BarrierShare(long damage, long ownerMa, float reflexRatio) =>
        Math.Min(WireLimits.Saturate(damage * (double)(ownerMa - BarrierMagicFloor) * reflexRatio * BarrierPercent), WireLimits.Saturate(damage * BarrierCap));

    private static bool Unabsorbable(IncomingHit hit) => (hit.Flags & (FlagUnabsorbable | FlagUnabsorbableOther)) != 0;
}
