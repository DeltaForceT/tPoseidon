using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Skills;

public static class SkillFormulaSupport
{
    public static bool CoversDamage(int actionId) =>
        actionId is SkillActions.Punch or SkillActions.FairyOfMagic or SkillActions.StoneThrowing or SkillActions.WarmingUp or SkillActions.ManaArrow or SkillActions.TornadoBomb
        || SkillHitShapes.Find(actionId) is not null
        || SkillAreaShapes.Find(actionId) is not null
        || ChainHits.IsChain(actionId)
        || PolarBearHits.CountOf(actionId) > 0;

    public static bool CoversHeal(int actionId) =>
        actionId is SkillActions.Cure or SupportSkills.FirstAid or SupportSkills.HeartsGrace;

    public static bool CoversBuff(int actionId) =>
        Effects.SkillEffectKinds.Find(actionId) is { Instant: Effects.SkillInstant.None };

    public static IReadOnlyList<FormulaKind> KindsFor(int actionId)
    {
        var kinds = new List<FormulaKind>(3);
        if (CoversDamage(actionId))
        {
            kinds.Add(FormulaKind.Damage);
        }

        if (CoversHeal(actionId))
        {
            kinds.Add(FormulaKind.Heal);
        }

        if (CoversBuff(actionId))
        {
            kinds.Add(FormulaKind.Buff);
        }

        return kinds;
    }

    public static bool Covers(int actionId, FormulaKind kind) => kind switch
    {
        FormulaKind.Damage => CoversDamage(actionId),
        FormulaKind.Heal => CoversHeal(actionId),
        _ => CoversBuff(actionId),
    };
}
