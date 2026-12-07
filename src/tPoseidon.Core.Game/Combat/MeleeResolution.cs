using tPoseidon.Core.Common;

namespace tPoseidon.Core.Game.Combat;

public readonly record struct MeleeOutcome(long Damage, byte Result, byte ArmedNext);

public static class MeleeResolution
{
    public const byte ResultHit = 0;
    public const byte ResultMiss = 1;
    public const byte ResultBlock = 2;
    public const byte ResultCritical = 3;
    public const byte ResultStrongCritical = 4;
    public const byte ResultFinishingFlag = 0x80;
    public const byte ResultKindMask = 0x7F;

    public const byte NotArmed = 0;

    private const int PerMille = 1000;
    private const int PerCent = 100;
    private const int HighestChance = 90;
    private const int LowestLevelScaledChance = 10;
    private const double HvScale = 100.0;
    private const double HitBase = 80.0;
    private static readonly double HitSlope = 0.4f;
    private static readonly double EvadeSlope = 0.2f;
    private static readonly double BlockSlope = 0.5f;
    private const float HitCap = 99f;
    private const float EvadeCap = 20f;
    private const float BlockCap = 50f;
    private const double PerMilleScale = 10.0;
    private const double LevelScaledWeight = 15.0;
    private const double DefenceShare = 0.75;
    private const double CriticalAttackShare = 1.5;
    private const double StrongCriticalFactor = 1.3;

    public static MeleeOutcome PlayerAgainstMonster(
        long attackerAp,
        long attackerAc,
        long attackerLk,
        byte armed,
        long targetDp,
        long targetHv,
        long targetLk,
        long targetHp,
        Random rng,
        int criticalBonus = 0,
        bool targetDefenceParalysed = false,
        bool criticalsCancelled = false)
    {
        ArgumentNullException.ThrowIfNull(rng);

        var held = armed;
        if (criticalsCancelled) armed = NotArmed;

        var hit = KrRand.Below(rng, PerMille) < PerMilleThreshold(HitBase + HitSlope * (attackerAc - 50), HitCap);
        var evade = KrRand.Below(rng, PerMille) < PerMilleThreshold(EvadeSlope * targetHv, EvadeCap);
        var block = KrRand.Below(rng, PerMille) < PerMilleThreshold(BlockSlope * targetLk, BlockCap);
        if (targetDefenceParalysed)
        {
            hit = true;
            evade = false;
            block = false;
        }

        if (!hit || evade || block)
        {
            var rearmed = KrRand.Below(rng, PerCent) < Math.Min(90, attackerLk + 50);
            var armedNext = !rearmed
                ? held
                : attackerAc > targetHv + 60 ? ResultStrongCritical : ResultCritical;
            return new MeleeOutcome(0, !hit || evade ? ResultMiss : ResultBlock, armedNext);
        }
        if (armed == ResultCritical)
        {
            return Finish(Critical(attackerAp, targetDp), ResultCritical, targetHp);
        }
        if (armed == ResultStrongCritical)
        {
            return Finish(StrongCritical(attackerAp, targetDp), ResultStrongCritical, targetHp);
        }

        if (criticalsCancelled)
        {
            return Finish(Normal(attackerAp, targetDp), ResultHit, targetHp, held);
        }
        if (KrRand.Below(rng, PerCent) >= Math.Min(90, attackerLk + 30 + criticalBonus))
        {
            return Finish(Normal(attackerAp, targetDp), ResultHit, targetHp);
        }
        if (KrRand.Below(rng, PerCent) >= Math.Min(90, attackerAc - 50))
        {
            return Finish(Critical(attackerAp, targetDp), ResultCritical, targetHp);
        }
        return Finish(StrongCritical(attackerAp, targetDp), ResultStrongCritical, targetHp);
    }

    public static MeleeOutcome MonsterAgainstPlayer(
        long attackerAp,
        long attackerAc,
        long attackerLk,
        int attackerLevel,
        bool levelScaledAccuracy,
        long targetDp,
        long targetHv,
        long targetLk,
        int targetLevel,
        long targetHp,
        bool targetProtected,
        Random rng,
        bool targetDefenceParalysed = false,
        bool criticalsCancelled = false)
    {
        ArgumentNullException.ThrowIfNull(rng);

        bool hit;
        var evade = false;
        var block = false;
        if (levelScaledAccuracy)
        {
            var levelRatio = (double)targetLevel / Math.Max(1, attackerLevel);
            var chance = WireLimits.Saturate(attackerAc
                - (targetHv / HvScale * LevelScaledWeight + levelRatio * LevelScaledWeight));
            hit = KrRand.Below(rng, PerCent) < Math.Max(LowestLevelScaledChance, chance);
        }
        else
        {
            hit = KrRand.Below(rng, PerCent) < Math.Min(HighestChance, attackerAc);
            evade = KrRand.Below(rng, PerCent) < Math.Min(HighestChance, targetHv);
            block = KrRand.Below(rng, PerCent) < Math.Min(HighestChance, targetLk);
        }

        if (targetDefenceParalysed)
        {
            hit = true;
            evade = false;
            block = false;
        }

        if (targetProtected)
        {
            return new MeleeOutcome(0, ResultBlock, NotArmed);
        }
        if (!hit || evade)
        {
            return new MeleeOutcome(0, ResultMiss, NotArmed);
        }
        if (block)
        {
            return new MeleeOutcome(0, ResultBlock, NotArmed);
        }
        if (criticalsCancelled || KrRand.Below(rng, PerCent) >= Math.Min(HighestChance, attackerLk + 30))
        {
            return Finish(Normal(attackerAp, targetDp), ResultHit, targetHp);
        }
        if (KrRand.Below(rng, PerCent) >= Math.Min(HighestChance, attackerAc - 50))
        {
            return Finish(Critical(attackerAp, targetDp), ResultCritical, targetHp);
        }
        return Finish(StrongCritical(attackerAp, targetDp), ResultStrongCritical, targetHp);
    }

    private static int PerMilleThreshold(double chance, float cap)
    {
        var stored = (float)chance;
        if (stored > cap) stored = cap;
        return (int)(stored * PerMilleScale);
    }

    public static long Normal(long ap, long dp) => Math.Max(0L, WireLimits.Saturate(ap - DefenceShare * dp));

    public static long Critical(long ap, long dp) => Math.Max(1L, WireLimits.Saturate(CriticalAttackShare * ap - DefenceShare * dp));

    public static long StrongCritical(long ap, long dp) => WireLimits.Saturate(Critical(ap, dp) * StrongCriticalFactor);

    private static MeleeOutcome Finish(long damage, byte kind, long targetHp, byte armedNext = NotArmed)
        => new(damage, damage >= targetHp ? (byte)(kind | ResultFinishingFlag) : kind, armedNext);
}
