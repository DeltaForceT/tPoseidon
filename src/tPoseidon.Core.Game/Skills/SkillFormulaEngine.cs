using tPoseidon.Core.Common;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Skills;

public readonly record struct FormulaContext(SkillAttacker Attacker, SkillTarget Target, SkillTableRow? Row, int HitIndex = 0, IReadOnlyDictionary<int, int>? Learned = null);

public static class SkillFormulaEngine
{
    public const string ApplyRatioColumn = "ApplyRatio";

    private const double PercentScale = 100.0;
    private const int MillisecondsPerSecond = 1000;

    public static double Evaluate(FormulaExpression expression, in FormulaContext context, Random? rng = null)
    {
        ArgumentNullException.ThrowIfNull(expression);
        double total = 0;
        foreach (var term in expression.Terms)
        {
            var product = term.Factor;
            foreach (var factor in term.Factors)
            {
                product *= Math.Min(Read(factor.Source, factor.Column, context), factor.Max ?? double.PositiveInfinity);
            }

            if (term.Divisor is { } divisor)
            {
                product /= divisor;
            }

            total += term.SinglePrecision ? (float)product : product;
        }

        if (expression.SinglePrecision)
        {
            total = (float)total;
        }

        if (expression.WholeTerms)
        {
            total = Math.Truncate(total);
        }

        foreach (var scale in expression.Scales)
        {
            total *= scale.Kind switch
            {
                FormulaScaleKind.Times => scale.A,
                FormulaScaleKind.PerLevel => scale.A + scale.B * context.Attacker.Level,
                FormulaScaleKind.Column => scale.A * (context.Row?.Value(scale.Column) ?? 0f),
                FormulaScaleKind.Stat => scale.A * Read(scale.Source, scale.Column, context),
                _ => RandomBetween(scale, context, rng),
            };
        }

        foreach (var condition in expression.Conditions)
        {
            if (!Holds(condition, context))
            {
                continue;
            }

            total = condition.Effect == FormulaEffect.Times ? total * condition.Amount : total + condition.Amount;
        }

        if (expression.Floor is { } floor)
        {
            total = Math.Max(total, floor);
        }

        if (expression.Cap is { } cap)
        {
            total = Math.Min(total, cap);
        }

        return double.IsFinite(total) ? total : 0;
    }

    public static long Power(FormulaExpression expression, in FormulaContext context, Random? rng = null) =>
        Math.Max(0L, WireLimits.Saturate(Math.Truncate(Evaluate(expression, context, rng))));

    public static SkillHit Hit(
        SkillFormula formula, SkillAttacker attacker, SkillTarget target, SkillTableRow row, int defaultElement, Random rng,
        int hitIndex = 0, IReadOnlyDictionary<int, int>? learned = null)
    {
        ArgumentNullException.ThrowIfNull(formula);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(rng);
        var expression = hitIndex > 0 && formula.NextHits is { IsEmpty: false } next ? next : formula.Value ?? new FormulaExpression();
        var power = Power(expression, new FormulaContext(attacker, target, row, hitIndex, learned), rng);
        return Roll(formula, power, attacker, target, row, defaultElement, rng);
    }

    public static SkillHit Roll(SkillFormula formula, long power, SkillAttacker attacker, SkillTarget target, SkillTableRow row, int defaultElement, Random rng)
    {
        ArgumentNullException.ThrowIfNull(formula);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(rng);
        var accuracyColumn = string.IsNullOrEmpty(formula.AccuracyColumn) ? ApplyRatioColumn : formula.AccuracyColumn;
        var accuracy = (float)(formula.Accuracy ?? row.Value(accuracyColumn) ?? 1f);
        var turnsMagic = formula.MagicWhenElement && attacker.ElementBonus > 0;
        var magic = formula.Magic || turnsMagic;
        var element = turnsMagic ? formula.MagicElement ?? formula.Element ?? defaultElement : formula.Element ?? defaultElement;
        var rolling = formula.AlwaysHits ? attacker with { AlwaysHits = true } : attacker;
        var defended = Defended(target, formula, row, magic);
        var loss = formula.LossLessAccuracy ? formula.MagicLoss - attacker.Ac : formula.MagicLoss;
        return magic
            ? SkillDamage.Magic(rolling, power, defended, accuracy, loss, element, rng)
            : SkillDamage.Physical(rolling, power, defended, accuracy, element, rng);
    }

    public static long HealAmount(SkillFormula formula, SkillAttacker caster, SkillTarget healed, SkillTableRow row, Random? rng = null)
    {
        ArgumentNullException.ThrowIfNull(formula);
        return Power(formula.Value ?? new FormulaExpression(), new FormulaContext(caster, healed, row), rng);
    }

    public static float? BuffAmount(SkillFormula formula, SkillAttacker caster, SkillTarget owner, SkillTableRow row, Random? rng = null)
    {
        ArgumentNullException.ThrowIfNull(formula);
        return formula.Value is { IsEmpty: false } value ? (float)Evaluate(value, new FormulaContext(caster, owner, row), rng) : null;
    }

    public static int? BuffDurationMs(SkillFormula formula, SkillAttacker caster, SkillTarget owner, SkillTableRow row, Random? rng = null)
    {
        ArgumentNullException.ThrowIfNull(formula);
        if (formula.Duration is not { IsEmpty: false } duration)
        {
            return null;
        }

        var seconds = Math.Max(0d, Evaluate(duration, new FormulaContext(caster, owner, row), rng));
        return (int)Math.Clamp(seconds * MillisecondsPerSecond, 0d, int.MaxValue);
    }

    public static double Read(FormulaSource source, string column, in FormulaContext context)
    {
        var attacker = context.Attacker;
        var target = context.Target;
        return source switch
        {
            FormulaSource.Constant => 1d,
            FormulaSource.Attack => attacker.Ap,
            FormulaSource.MagicAttack => attacker.Ma,
            FormulaSource.Accuracy => attacker.Ac,
            FormulaSource.Luck => attacker.Lk,
            FormulaSource.Dig => attacker.Da,
            FormulaSource.Avoid => attacker.Hv,
            FormulaSource.Dexterity => attacker.Dx,
            FormulaSource.Defence => attacker.Dp,
            FormulaSource.Level => attacker.Level,
            FormulaSource.Life => attacker.Hp,
            FormulaSource.MaxLife => attacker.MaxHp,
            FormulaSource.MissingLife => Math.Max(0L, attacker.MaxHp - attacker.Hp),
            FormulaSource.CarriedWeight => attacker.Weight,
            FormulaSource.WeaponDig => attacker.WeaponDa,
            FormulaSource.ElementBonus => attacker.ElementBonus,
            FormulaSource.TargetMaxLife => target.MaxHp,
            FormulaSource.TargetLife => target.Hp,
            FormulaSource.TargetMissingLife => Math.Max(0L, target.MaxHp - target.Hp),
            FormulaSource.TargetLevel => target.Level,
            FormulaSource.TargetDefence => target.Dp,
            FormulaSource.TargetMagicDefence => target.Md,
            FormulaSource.TargetAvoid => target.Hv,
            FormulaSource.TargetLuck => target.Lk,
            FormulaSource.Column => context.Row?.Value(column) ?? 0f,
            FormulaSource.HitNumber => context.HitIndex,
            FormulaSource.LearnedLevel => int.TryParse(column, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var skillId) && context.Learned is { } learned ? learned.GetValueOrDefault(skillId) : 0,
            _ => 0d,
        };
    }

    private static double RandomBetween(FormulaScale scale, in FormulaContext context, Random? rng)
    {
        var upper = string.IsNullOrEmpty(scale.Column) ? scale.B : Math.Max(1d, context.Row?.Value(scale.Column) ?? 1f);
        var low = (int)Math.Ceiling(Math.Min(scale.A, upper));
        var high = (int)Math.Floor(Math.Max(scale.A, upper));
        if (high <= low)
        {
            return low;
        }

        return low + (rng ?? Random.Shared).Next(high - low + 1);
    }

    private static bool Holds(FormulaCondition condition, in FormulaContext context)
    {
        var measured = condition.Subject switch
        {
            FormulaSubject.CasterLifePercent => Percent(context.Attacker.Hp, context.Attacker.MaxHp),
            FormulaSubject.TargetLifePercent => Percent(context.Target.Hp, context.Target.MaxHp),
            FormulaSubject.CasterLevel => context.Attacker.Level,
            FormulaSubject.TargetLevel => context.Target.Level,
            _ => context.Attacker.Level - context.Target.Level,
        };
        return condition.Compare switch
        {
            FormulaCompare.Below => measured < condition.Threshold,
            FormulaCompare.AtMost => measured <= condition.Threshold,
            FormulaCompare.Above => measured > condition.Threshold,
            _ => measured >= condition.Threshold,
        };
    }

    private static double Percent(long part, long whole) => whole <= 0 ? 100d : part * PercentScale / whole;

    private static SkillTarget Defended(SkillTarget target, SkillFormula formula, SkillTableRow row, bool magic)
    {
        if (magic)
        {
            return formula.DefencePierce > 0 ? target with { Md = (long)Math.Truncate(target.Md * (100 - formula.DefencePierce) / PercentScale) } : target;
        }

        var basis = formula.BaseDefence ? target with { Dp = target.BaseDp } : target;
        if (!string.IsNullOrEmpty(formula.DefenceKeepColumn))
        {
            return basis with { Dp = (long)Math.Truncate(basis.Dp * ((row.Amount(formula.DefenceKeepColumn) ?? 0) / PercentScale)) };
        }

        return formula.DefencePierce > 0 ? basis with { Dp = (long)Math.Truncate(basis.Dp * (100 - formula.DefencePierce) / PercentScale) } : basis;
    }
}
