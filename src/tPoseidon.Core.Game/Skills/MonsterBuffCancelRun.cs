namespace tPoseidon.Core.Game.Skills;

public readonly record struct BuffCancelEntry(int ActionId, long Damage);

public sealed record BuffCancelRun(DateTimeOffset Due, ushort MapId, ushort MonsterId, ushort VictimId, IReadOnlyList<BuffCancelEntry> Entries, int IntervalMs)
{
    public tPoseidon.Core.Data.MonsterEntity? Caster { get; init; }

    public tPoseidon.Core.Data.MonsterEntity? CasterFor(tPoseidon.Core.Data.MonsterEntity? held) => held ?? Caster;

    public static BuffCancelRun? Start(
        DateTimeOffset now, ushort mapId, ushort monsterId, ushort victimId, IReadOnlyList<int> actionIds,
        long power, long step, int bonusRange, int intervalMs, Random rng)
    {
        ArgumentNullException.ThrowIfNull(actionIds);
        ArgumentNullException.ThrowIfNull(rng);
        if (actionIds.Count == 0) return null;
        var entries = new List<BuffCancelEntry>(actionIds.Count);
        for (var index = 0; index < actionIds.Count; index++)
        {
            entries.Add(new BuffCancelEntry(actionIds[index], MonsterSkills.BuffCancelDamage(power, step, index, MonsterSkills.BuffCancelBonus(bonusRange, rng))));
        }
        return new BuffCancelRun(now.AddMilliseconds(intervalMs), mapId, monsterId, victimId, entries, intervalMs);
    }

    public bool IsDue(DateTimeOffset now, ushort mapId) => MapId == mapId && now >= Due;

    public BuffCancelEntry Current => Entries[0];

    public BuffCancelRun? After(DateTimeOffset now) =>
        Entries.Count > 1 ? this with { Due = now.AddMilliseconds(IntervalMs), Entries = Entries.Skip(1).ToList() } : null;
}
