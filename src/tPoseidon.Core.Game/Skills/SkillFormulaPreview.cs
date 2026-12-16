using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Skills;

public sealed record FormulaDummy(SkillAttacker Attacker, SkillTarget Target)
{
    public IReadOnlyDictionary<int, int> Learned { get; init; } = new Dictionary<int, int> { [ChainHits.ComboFirstSkill] = 6, [ChainHits.ComboSecondSkill] = 4 };
}

public sealed record FormulaNumbers(long Power, long Normal, long Critical, int HitChance, int CriticalChance, long Heal, double Amount, double Seconds);

public sealed class ScriptedRandom(int hitRoll, int criticalRoll) : Random
{
    private int _calls;

    public override int Next(int maxValue)
    {
        if (maxValue != KrRand.Range)
        {
            return (maxValue - 1) / 2;
        }

        return _calls++ == 0 ? hitRoll : criticalRoll;
    }

    public override int Next(int minValue, int maxValue) => minValue + (maxValue - minValue - 1) / 2;
}

public static class SkillFormulaPreview
{
    public const int Percent = 100;

    public static FormulaDummy DefaultDummy { get; } = new(
        new SkillAttacker(900, 300, 700, 120, 45, 80, 4000, 6000, 150, 7, 200, 40, 0f, 500, 0),
        new SkillTarget(300, 100, 250, 90, 3000, 40, 0, 6000, 250));

    public static FormulaNumbers Custom(int actionId, SkillFormula formula, SkillTableRow row, FormulaDummy dummy)
    {
        ArgumentNullException.ThrowIfNull(formula);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(dummy);
        var context = new FormulaContext(dummy.Attacker, dummy.Target, row);
        switch (formula.Kind)
        {
            case FormulaKind.Heal:
                return Empty with { Heal = SkillFormulaEngine.HealAmount(formula, dummy.Attacker, dummy.Target, row, new ScriptedRandom(0, Percent - 1)) };
            case FormulaKind.Buff:
                return Empty with
                {
                    Amount = SkillFormulaEngine.BuffAmount(formula, dummy.Attacker, dummy.Target, row, new ScriptedRandom(0, Percent - 1)) ?? 0,
                    Seconds = (SkillFormulaEngine.BuffDurationMs(formula, dummy.Attacker, dummy.Target, row, new ScriptedRandom(0, Percent - 1)) ?? 0) / 1000.0,
                };
            default:
            {
                var power = SkillFormulaEngine.Power(formula.Value ?? new FormulaExpression(), context, new ScriptedRandom(0, Percent - 1));
                var custom = row with { Formula = formula };
                return Rolled(power, custom, dummy, rng => OriginalHits(actionId, custom, dummy, rng));
            }
        }
    }

    public static FormulaNumbers? Original(int actionId, FormulaKind kind, SkillTableRow row, FormulaDummy dummy)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(dummy);
        var plain = row.Formula is null ? row : row with { Formula = null };
        switch (kind)
        {
            case FormulaKind.Damage when SkillFormulaSupport.CoversDamage(actionId):
            {
                var power = SkillFormulaPresets.OriginalOf(actionId) is { Value: { } value }
                    ? SkillFormulaEngine.Power(value, new FormulaContext(dummy.Attacker, dummy.Target, plain), new ScriptedRandom(0, Percent - 1))
                    : 0;
                return Rolled(power, plain, dummy, rng => OriginalHits(actionId, plain, dummy, rng));
            }
            case FormulaKind.Heal when SkillFormulaSupport.CoversHeal(actionId):
                return Empty with { Heal = OriginalHeal(actionId, plain, dummy) };
            case FormulaKind.Buff when Effects.SkillEffectKinds.Find(actionId) is { Instant: Effects.SkillInstant.None } buff:
                return Empty with
                {
                    Amount = plain.Value(buff.AmountColumn) ?? 0f,
                    Seconds = (buff.FixedDurationMs ?? (int)Math.Clamp((long)(plain.Amount(buff.DurationColumn) ?? 0) * buff.MillisecondsPerUnit, 0, int.MaxValue)) / 1000.0,
                };
            default:
                return null;
        }
    }

    public static IReadOnlyList<SkillHit> OriginalHits(int actionId, SkillTableRow row, FormulaDummy dummy, Random rng)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(dummy);
        ArgumentNullException.ThrowIfNull(rng);
        var attacker = dummy.Attacker;
        var target = dummy.Target;
        if (actionId == SkillActions.TornadoBomb)
        {
            return SkillActions.RollTornado(row, attacker, target, rng);
        }

        if (ChainHits.Find(actionId) is not null)
        {
            return ChainHits.Resolve(actionId, row, attacker, target, dummy.Learned, rng);
        }

        if (PolarBearHits.CountOf(actionId) > 0)
        {
            return PolarBearHits.Resolve(actionId, row, attacker, target, rng).Hits;
        }

        if (SkillHitShapes.Find(actionId) is null && SkillAreaShapes.Find(actionId) is { } area)
        {
            return [SkillAreaShapes.Hit(area, row, attacker, target, rng)];
        }

        return [SkillActions.Resolve(actionId, row, attacker, target, rng)];
    }

    public static long OriginalHeal(int actionId, SkillTableRow row, FormulaDummy dummy)
    {
        var ratio = row.Value(SupportSkills.RatioColumn) ?? 0f;
        return actionId switch
        {
            SkillActions.Cure => (long)Math.Truncate(dummy.Target.MaxHp * (double)ratio),
            SupportSkills.FirstAid => SupportSkills.FirstAidHeal(dummy.Attacker.Ma, dummy.Attacker.Lk, ratio),
            SupportSkills.HeartsGrace => SupportSkills.GraceHeal(dummy.Target.MaxHp, dummy.Attacker.Ma, ratio),
            _ => 0,
        };
    }

    private static FormulaNumbers Empty => new(0, 0, 0, 0, 0, 0, 0, 0);

    private static FormulaNumbers Rolled(long power, SkillTableRow row, FormulaDummy dummy, Func<Random, IReadOnlyList<SkillHit>> roll)
    {
        var normal = Sum(roll(new ScriptedRandom(0, Percent - 1)));
        var critical = Sum(roll(new ScriptedRandom(0, 0)));
        var hitChance = 0;
        var criticalChance = 0;
        for (var value = 0; value < Percent; value++)
        {
            if (roll(new ScriptedRandom(value, Percent - 1)) is { Count: > 0 } hits && hits[0].Kind != SkillDamage.KindMiss)
            {
                hitChance++;
            }

            if (roll(new ScriptedRandom(0, value)) is { Count: > 0 } crits && (crits[0].Kind & SkillDamage.KindMask) == SkillDamage.KindCritical)
            {
                criticalChance++;
            }
        }

        return new FormulaNumbers(power, normal, critical, hitChance, criticalChance, 0, 0, 0);
    }

    private static long Sum(IReadOnlyList<SkillHit> hits) => hits.Sum(hit => hit.Damage);
}
