namespace tPoseidon.Core.Game.Skills.Effects;

public static class EffectEndRules
{
    public static IReadOnlyList<SkillEffect> EndedWith(IEnumerable<SkillEffect> held, SkillEffect ended)
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(ended);
        if (!ended.IsApplied || ended.Kind.RemovesOnEnd == 0) return Array.Empty<SkillEffect>();
        return held.Where(other => !ReferenceEquals(other, ended) && other.Kind.ActionId == ended.Kind.RemovesOnEnd).ToList();
    }

    public static bool EndsRegistered(IEnumerable<SkillEffect> removed, SkillEffect registered)
    {
        ArgumentNullException.ThrowIfNull(removed);
        ArgumentNullException.ThrowIfNull(registered);
        return removed.Any(gone => gone.IsApplied && gone.Kind.RemovesOnEnd != 0 && gone.Kind.RemovesOnEnd == registered.Kind.ActionId);
    }

    public static IReadOnlyList<SkillEffect> Settled(IReadOnlyList<SkillEffect> candidates, IEnumerable<SkillEffect> ended)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(ended);
        var kept = candidates.ToList();
        var pending = new Queue<SkillEffect>(ended);
        while (true)
        {
            while (pending.Count > 0)
            {
                foreach (var dependent in EndedWith(kept, pending.Dequeue()))
                {
                    if (kept.Remove(dependent)) pending.Enqueue(dependent);
                }
            }
            var orphan = kept.FirstOrDefault(held => held.Kind.RequiresEffect != 0
                && !kept.Any(other => other.IsApplied && other.Kind.ActionId == held.Kind.RequiresEffect));
            if (orphan is null) return kept;
            kept.Remove(orphan);
            pending.Enqueue(orphan);
        }
    }
}
