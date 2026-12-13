namespace tPoseidon.Core.Game.Skills.Effects;

public sealed record MultiHitResolution(
    IReadOnlyList<SkillHit> Sent, IReadOnlyList<SkillHit> Hits, long Sum, int EventCount, TornadoOutcome Recorded);

public static class MultiHitEvents
{
    private const int KindHit = 0;

    public static bool IsCountedEvent(int actionId) => actionId is
        SkillActions.TornadoBomb or ChainHits.QuadPunch or ChainHits.TetraPunch or ChainHits.TwoHitCombo
        or ChainHits.FistFullOfGalders or ChainHits.BlazingStrike or GunSkills.DoubleShot
        or FormSkills.ChainOfKnives or FormSkills.UpThrow or PolarBearHits.DoubleHammer or PolarBearHits.OverSwing;

    public static TornadoShields ShieldsOf(IEnumerable<SkillEffect> held)
    {
        ArgumentNullException.ThrowIfNull(held);
        long gauge = 0;
        long bunker = 0;
        var guards = 0;
        foreach (var effect in held)
        {
            if (!effect.IsApplied || effect.Charges <= 0) continue;
            if (effect.Kind.GuardsHits)
            {
                if (guards == 0) guards = (int)Math.Min(effect.Charges, short.MaxValue);
            }
            else if (effect.Kind.AbsorbsHits && effect.Kind.ActionId == SkillEffectKinds.Shield)
            {
                if (gauge == 0) gauge = effect.Charges;
            }
            else if (effect.Kind.AbsorbsHits && effect.Kind.ActionId == FormSkills.BunkerDo)
            {
                if (bunker == 0) bunker = effect.Charges;
            }
        }
        return new TornadoShields(gauge, bunker, guards);
    }

    public static MultiHitResolution ResolveCounted(
        IReadOnlyList<SkillHit> hits, TornadoShields shields, int element, Func<IncomingHit, IncomingHit> intercept)
    {
        ArgumentNullException.ThrowIfNull(hits);
        ArgumentNullException.ThrowIfNull(intercept);
        var recorded = SkillActions.RecordTornadoHits(hits, shields);
        var sent = new SkillHit[hits.Count];
        for (var index = 0; index < hits.Count; index++)
        {
            var (damage, kind, third) = recorded.Slots[index];
            sent[index] = hits[index] with
            {
                Damage = damage,
                Kind = kind,
                GuardLeft = kind == IncomingHits.KindBlockedByGuard ? third : (ushort)0,
            };
        }
        if (recorded.Landed == 0) return new MultiHitResolution(sent, sent, 0, 0, recorded);
        var count = recorded.ResultCount;
        var incoming = new IncomingHit(
            recorded.Sum, IncomingHits.PhysicalType, KindHit, element, IncomingHits.FlagMultiHit, (ushort)Math.Min(count, ushort.MaxValue));
        var received = intercept(incoming);
        var shown = sent.Where(hit => hit.Damage > 0).Sum(hit => hit.Damage);
        if (received.Damage == shown) return new MultiHitResolution(sent, sent, received.Damage, count, recorded);
        var shared = Share(sent.Select(hit => hit.Damage).ToArray(), shown, received.Damage);
        var applied = sent.Select((hit, index) => hit.Damage > 0 ? hit with { Damage = shared[index] } : hit).ToArray();
        return new MultiHitResolution(sent, applied, received.Damage, count, recorded);
    }

    public static IReadOnlyList<SkillHit> ResolveSingleEvent(
        IReadOnlyList<SkillHit> hits, Func<IncomingHit, IncomingHit> intercept)
    {
        ArgumentNullException.ThrowIfNull(hits);
        ArgumentNullException.ThrowIfNull(intercept);
        if (hits.Count == 0) return hits;
        var damages = hits.Select(hit => (hit.Kind & SkillDamage.KindMask) == SkillDamage.KindMiss ? 0L : hit.Damage).ToArray();
        var landed = damages.Count(damage => damage > 0);
        var total = damages.Where(damage => damage > 0).Sum();
        if (landed == 0) return hits;
        var received = intercept(new IncomingHit(
            total, IncomingHits.PhysicalType, KindHit, hits[0].Element, 0, (ushort)Math.Min(landed, ushort.MaxValue)));
        if (received.Kind == IncomingHits.KindBlockedByGuard)
        {
            return hits
                .Select((hit, index) => damages[index] > 0 ? hit with { Damage = 0, Kind = IncomingHits.KindBlockedByGuard, GuardLeft = received.Extra } : hit)
                .ToArray();
        }
        if (received.Damage == total) return hits;
        var shared = Share(damages, total, received.Damage);
        return hits.Select((hit, index) => damages[index] > 0 ? hit with { Damage = shared[index] } : hit).ToArray();
    }

    public static ushort? GuardLeftOf(IReadOnlyList<SkillHit> hits)
    {
        ArgumentNullException.ThrowIfNull(hits);
        foreach (var hit in hits)
        {
            if (hit.Kind == IncomingHits.KindBlockedByGuard) return hit.GuardLeft;
        }
        return null;
    }

    public static ChainVictim ResolveVictim(
        ushort entityId, IReadOnlyList<SkillHit> hits, bool countedEvent, TornadoShields shields, Func<IncomingHit, IncomingHit> intercept)
    {
        if (!countedEvent) return new ChainVictim(entityId, ResolveSingleEvent(hits, intercept), hits);
        var resolution = ResolveCounted(hits, shields, hits.Count == 0 ? SkillActions.NoElement : hits[0].Element, intercept);
        return new ChainVictim(entityId, resolution.Hits, resolution.Sent, resolution.EventCount);
    }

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
