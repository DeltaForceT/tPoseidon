namespace tPoseidon.Core.Game.Skills.Effects;

public sealed record MultiHitResult(IReadOnlyList<long> Damages, bool BlockedByGuard, ushort GuardLeft)
{
    public long Sum => Damages.Sum();
}

public static class MultiHitEvents
{
    public const uint FlagSingleSumEvent = 0x10000;
    private const int KindHit = 0;

    public static bool IsCountedEvent(int actionId) => actionId is
        SkillActions.TornadoBomb or ChainHits.QuadPunch or ChainHits.TetraPunch or ChainHits.TwoHitCombo
        or ChainHits.FistFullOfGalders or ChainHits.BlazingStrike or GunSkills.DoubleShot
        or FormSkills.ChainOfKnives or FormSkills.UpThrow;

    public static ushort? GuardLeftOf(IReadOnlyList<SkillHit> hits)
    {
        ArgumentNullException.ThrowIfNull(hits);
        foreach (var hit in hits)
        {
            if (hit.Kind == IncomingHits.KindBlockedByGuard) return hit.GuardLeft;
        }
        return null;
    }

    public static MultiHitResult Resolve(
        IReadOnlyList<long> damages, int element, bool countedEvent, Func<IncomingHit, IncomingHit> intercept)
    {
        ArgumentNullException.ThrowIfNull(damages);
        ArgumentNullException.ThrowIfNull(intercept);
        var landed = damages.Count(damage => damage > 0);
        var total = damages.Where(damage => damage > 0).Sum();
        if (landed == 0) return new MultiHitResult(damages, false, 0);
        var incoming = new IncomingHit(
            total, IncomingHits.PhysicalType, KindHit, element,
            countedEvent ? IncomingHits.FlagMultiHit : FlagSingleSumEvent, (ushort)Math.Min(landed, ushort.MaxValue));
        var received = intercept(incoming);
        if (received.Kind == IncomingHits.KindBlockedByGuard)
        {
            return new MultiHitResult(damages.Select(_ => 0L).ToArray(), true, received.Extra);
        }
        if (received.Damage == total) return new MultiHitResult(damages, false, 0);
        return new MultiHitResult(Share(damages, total, received.Damage), false, 0);
    }

    public static IReadOnlyList<SkillHit> Resolve(
        IReadOnlyList<SkillHit> hits, bool countedEvent, Func<IncomingHit, IncomingHit> intercept)
    {
        ArgumentNullException.ThrowIfNull(hits);
        if (hits.Count == 0) return hits;
        var damages = hits.Select(hit => (hit.Kind & SkillDamage.KindMask) == SkillDamage.KindMiss ? 0L : hit.Damage).ToArray();
        var result = Resolve(damages, hits[0].Element, countedEvent, intercept);
        if (!result.BlockedByGuard && result.Damages.SequenceEqual(damages)) return hits;
        var rebuilt = new SkillHit[hits.Count];
        for (var index = 0; index < hits.Count; index++)
        {
            var hit = hits[index];
            if (hit.Damage <= 0 || (hit.Kind & SkillDamage.KindMask) == SkillDamage.KindMiss) rebuilt[index] = hit;
            else if (result.BlockedByGuard) rebuilt[index] = hit with { Damage = 0, Kind = IncomingHits.KindBlockedByGuard, GuardLeft = result.GuardLeft };
            else rebuilt[index] = hit with { Damage = result.Damages[index] };
        }
        return rebuilt;
    }

    public static ChainVictim ResolveVictim(
        ushort entityId, IReadOnlyList<SkillHit> hits, bool countedEvent, Func<IncomingHit, IncomingHit> intercept) =>
        new(entityId, Resolve(hits, countedEvent, intercept), hits);

    public static PolarBearOutcome ResolvePolarBear(
        IReadOnlyList<SkillHit> hits, bool countedEvent, Func<IncomingHit, IncomingHit> intercept) =>
        new(Resolve(hits, countedEvent, intercept), hits);

    private static long[] Share(IReadOnlyList<long> damages, long total, long received)
    {
        var shared = new long[damages.Count];
        var last = -1;
        long given = 0;
        for (var index = 0; index < damages.Count; index++)
        {
            if (damages[index] <= 0) continue;
            shared[index] = (long)((double)damages[index] / total * received);
            given += shared[index];
            last = index;
        }
        if (last >= 0) shared[last] += received - given;
        return shared;
    }
}
