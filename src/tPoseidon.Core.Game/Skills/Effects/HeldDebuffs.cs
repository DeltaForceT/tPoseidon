namespace tPoseidon.Core.Game.Skills.Effects;

public static class HeldDebuffs
{
    public static readonly IReadOnlyList<sbyte> ClassesClearedOnDeath = new sbyte[] { 0, 1, 7 };

    public static bool IsHeldDebuff(SkillEffect effect) => effect.Kind.HeldDebuff;

    public static bool ClearedOnDeath(SkillEffect effect) =>
        ClassesClearedOnDeath.Contains(effect.EsClass);

    public static int ConditionOf(IEnumerable<SkillEffect> held) =>
        held.Where(effect => effect.IsApplied && !effect.EndRequested && !effect.ConditionSuppressed && effect.ElapsedMs >= effect.Kind.HoldDelayMs
                && (effect.Kind.Periodic != SkillPeriodicHit.DelayedHold || effect.PeriodCount > 0))
            .Aggregate(0, (mask, effect) => mask | effect.Kind.PlayerCondition);

    public static bool HoldsFreeMotion(IEnumerable<SkillEffect> holder) =>
        holder.Any(effect => effect.IsApplied && effect.Kind.ActionId == MonsterSkills.FreeMotionScroll);

    public static SkillEffectMode ModeAtCast(SkillEffectKind kind, SkillEffectMode rolled, IEnumerable<SkillEffect> holder) =>
        kind.FreeMotionImmune && HoldsFreeMotion(holder) ? SkillEffectMode.Failed : rolled;

    public static void StartHold(SkillEffect hold, IEnumerable<SkillEffect> holder)
    {
        if (hold.PeriodCount > 0 || !hold.IsApplied) return;
        hold.PeriodCount = 1;
        if (hold.Kind.FreeMotionImmune && HoldsFreeMotion(holder)) hold.ConditionSuppressed = true;
    }

    public static int EndAll(IEnumerable<SkillEffect> held)
    {
        var ended = 0;
        foreach (var effect in held.Where(ClearedOnDeath).Where(effect => !effect.EndRequested))
        {
            effect.EndNow();
            ended++;
        }
        return ended;
    }
}
