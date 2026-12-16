using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Skills;

public sealed record FormulaPreset(string Key, FormulaKind Kind, SkillFormula Formula);

public static class SkillFormulaPresets
{
    public const string RatioColumn = "Ratio";
    public const string CountColumn = "Count";
    public const string PowerColumn = "AP";
    public const string FlatColumn = "addAP";
    public const string LifeRatioColumn = "HPRatio";
    public const string LevelRatioColumn = "Ratio1";
    public const string FlatPowerColumn = "Ratio2";
    public const string ThunderPowerColumn = "M_AP";
    public const string ThunderCountColumn = "MaxCount";
    public const string ThunderAccuracyColumn = "ApplyRT";
    public const string DefenceKeepColumn = "DisDefenceRatio";
    public const double TargetLifeShare = 0.1f;
    public const double GalderPowerScale = 100.0;
    public const double ElementPercentDivisor = 100.0;
    public const double MissingLifeDivisor = 10.0;
    public const double LifeEighthDivisor = 8.0;
    public const double DigShareDivisor = 100.0;

    private static readonly Lazy<IReadOnlyList<FormulaPreset>> Catalog = new(Build);

    public static IReadOnlyList<FormulaPreset> All => Catalog.Value;

    public static FormulaPreset? Find(string key) => All.FirstOrDefault(preset => string.Equals(preset.Key, key, StringComparison.Ordinal));

    public static SkillFormula? OriginalOf(int actionId, FormulaKind kind)
    {
        if (kind == FormulaKind.Buff)
        {
            return Effects.SkillEffectKinds.Find(actionId) is { Instant: Effects.SkillInstant.None } buff
                ? BuffOf(buff.AmountColumn, buff.DurationColumn, buff.MillisecondsPerUnit, buff.FixedDurationMs)
                : null;
        }

        return OriginalOf(actionId) is { } found && found.Kind == kind ? found : null;
    }

    public static SkillFormula? OriginalOf(int actionId)
    {
        if (SkillHitShapes.Find(actionId) is { } shape)
        {
            return FromShape(shape);
        }

        if (SkillAreaShapes.Find(actionId) is { } area)
        {
            return FromArea(area);
        }

        if (actionId is SkillActions.Punch or SkillActions.StoneThrowing or SkillActions.WarmingUp)
        {
            return Physical(new FormulaExpression
            {
                Terms = [Term(FormulaSource.Attack), new FormulaTerm { Source = FormulaSource.Level, Max = SkillActions.LevelCap, Also = [Reference(FormulaSource.Column, LevelRatioColumn)] }, Column(FlatPowerColumn)],
            });
        }

        if (actionId == SkillActions.FairyOfMagic)
        {
            return new SkillFormula
            {
                Kind = FormulaKind.Damage, Magic = true, Element = SkillActions.NoPropertyElement,
                Value = new FormulaExpression { Terms = [Term(FormulaSource.Attack), Column(FlatPowerColumn)] },
                Preset = "fairy",
            };
        }

        if (actionId == SkillActions.TornadoBomb)
        {
            return Physical(new FormulaExpression { Terms = [Term(FormulaSource.Attack), Column(PowerColumn)] });
        }

        if (actionId == SkillActions.ManaArrow)
        {
            return new SkillFormula
            {
                Kind = FormulaKind.Damage, Magic = true, Element = SkillActions.NoPropertyElement, MagicLoss = SkillActions.ManaArrowMagicLoss, Accuracy = 1,
                Value = new FormulaExpression { Terms = [Column(PowerColumn)] },
                Preset = "arrow",
            };
        }

        if (ChainHits.Find(actionId) is not null && actionId is ChainHits.QuadPunch or ChainHits.TetraPunch or ChainHits.BlazingStrike)
        {
            return Physical(AttackTimesRatio());
        }

        if (actionId == ChainHits.FistFullOfGalders)
        {
            return new SkillFormula
            {
                Kind = FormulaKind.Damage, DefencePierce = 100,
                Value = new FormulaExpression { Terms = [Column(RatioColumn, GalderPowerScale)] },
                Preset = "galders",
            };
        }

        if (actionId == PolarBearHits.DoubleHammer)
        {
            return Physical(AttackTimesRatio());
        }

        if (actionId == PolarBearHits.OverSwing)
        {
            return Physical(new FormulaExpression
            {
                Terms =
                [
                    new FormulaTerm { Source = FormulaSource.Attack, Also = [Reference(FormulaSource.Column, RatioColumn)] },
                    new FormulaTerm { Source = FormulaSource.Dig, Also = [Reference(FormulaSource.Column, PolarBearHits.DaRatioColumn), Reference(FormulaSource.HitNumber)] },
                ],
            });
        }

        if (actionId == ChainHits.TwoHitCombo)
        {
            return TwoHitComboFormula();
        }

        if (actionId == SkillActions.Cure)
        {
            return CureFormula();
        }

        if (actionId == SupportSkills.FirstAid)
        {
            return new SkillFormula
            {
                Kind = FormulaKind.Heal,
                Value = new FormulaExpression
                {
                    Terms = [new FormulaTerm { Source = FormulaSource.MagicAttack, Factor = 0.5, Also = [Reference(FormulaSource.Column, RatioColumn)] }, new FormulaTerm { Source = FormulaSource.Luck, Factor = 0.5, Also = [Reference(FormulaSource.Column, RatioColumn)] }],
                },
                Preset = "firstaid",
            };
        }

        if (actionId == SupportSkills.HeartsGrace)
        {
            return new SkillFormula
            {
                Kind = FormulaKind.Heal,
                Value = new FormulaExpression
                {
                    Terms = [new FormulaTerm { Source = FormulaSource.TargetMaxLife, Also = [Reference(FormulaSource.Column, RatioColumn)] }, new FormulaTerm { Source = FormulaSource.MagicAttack, Factor = 40, Also = [Reference(FormulaSource.Column, RatioColumn)] }],
                },
                Preset = "grace",
            };
        }

        return Effects.SkillEffectKinds.Find(actionId) is { Instant: Effects.SkillInstant.None } kind
            ? BuffOf(kind.AmountColumn, kind.DurationColumn, kind.MillisecondsPerUnit, kind.FixedDurationMs)
            : null;
    }

    public static SkillFormula BuffOf(string amountColumn, string durationColumn, int millisecondsPerUnit, int? fixedDurationMs = null) => new()
    {
        Kind = FormulaKind.Buff,
        Value = new FormulaExpression { Terms = [Column(amountColumn)] },
        Duration = new FormulaExpression
        {
            Terms = fixedDurationMs is { } fixedMs ? [Term(FormulaSource.Constant, fixedMs / 1000.0)] : [Column(durationColumn, millisecondsPerUnit / 1000.0)],
        },
        Preset = "buff",
    };

    public static FormulaTerm Term(FormulaSource source, double factor = 1d) => new() { Source = source, Factor = factor };

    public static FormulaTerm Divided(FormulaSource source, double divisor, bool singlePrecision = false) => new() { Source = source, Divisor = divisor, SinglePrecision = singlePrecision };

    public static FormulaTerm Column(string column, double factor = 1d) => new() { Source = FormulaSource.Column, Column = column, Factor = factor };

    public static FormulaRef Reference(FormulaSource source, string column = "") => new() { Source = source, Column = column };

    private static SkillFormula TwoHitComboFormula()
    {
        const double step = (double)0.2f;
        const double constant = 20 * step - 3.0;
        var first = Reference(FormulaSource.LearnedLevel, ChainHits.ComboFirstSkill.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var second = Reference(FormulaSource.LearnedLevel, ChainHits.ComboSecondSkill.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var ratio = Reference(FormulaSource.Column, RatioColumn);
        return new SkillFormula
        {
            Kind = FormulaKind.Damage,
            Value = new FormulaExpression
            {
                Terms =
                [
                    new FormulaTerm { Source = FormulaSource.LearnedLevel, Column = first.Column, Factor = step, Also = [Reference(FormulaSource.Attack), ratio] },
                    new FormulaTerm { Source = FormulaSource.Attack, Factor = constant, Also = [ratio] },
                ],
            },
            NextHits = new FormulaExpression
            {
                Terms =
                [
                    new FormulaTerm { Source = FormulaSource.LearnedLevel, Column = second.Column, Factor = step * 0.75, Also = [Reference(FormulaSource.Attack), ratio] },
                    new FormulaTerm { Source = FormulaSource.LearnedLevel, Column = second.Column, Factor = step * 0.75 * 16, Also = [Reference(FormulaSource.Avoid), ratio] },
                    new FormulaTerm { Source = FormulaSource.Attack, Factor = constant * 0.75, Also = [ratio] },
                    new FormulaTerm { Source = FormulaSource.Avoid, Factor = constant * 0.75 * 16, Also = [ratio] },
                ],
            },
            Preset = "combo",
        };
    }

    private static SkillFormula CureFormula() => new()
    {
        Kind = FormulaKind.Heal,
        Value = new FormulaExpression { Terms = [new FormulaTerm { Source = FormulaSource.TargetMaxLife, Also = [Reference(FormulaSource.Column, RatioColumn)] }] },
        Preset = "cure",
    };

    private static FormulaExpression AttackTimesRatio() => new() { Terms = [Term(FormulaSource.Attack)], Scales = [new FormulaScale { Kind = FormulaScaleKind.Column, Column = RatioColumn }] };

    private static SkillFormula Physical(FormulaExpression value) => new() { Kind = FormulaKind.Damage, Value = value, Preset = "physical" };

    private static SkillFormula FromShape(SkillHitShape shape)
    {
        var (value, accuracyColumn) = PowerExpression(shape.Power);
        var coefficient = shape.CoefficientIsOne ? 1d : (double?)null;
        var column = shape.CoefficientIsRatio ? RatioColumn : shape.Power == SkillPowerRule.MagicPowerRandomTimes ? ThunderAccuracyColumn : accuracyColumn;
        var magic = shape.Kind == SkillHitKind.Magic;
        return new SkillFormula
        {
            Kind = FormulaKind.Damage,
            Magic = magic,
            MagicWhenElement = shape.MagicWhenElement,
            MagicElement = shape.MagicWhenElement ? SkillHitShapes.FireElement : null,
            Value = value,
            Accuracy = coefficient,
            AccuracyColumn = coefficient is null ? column : string.Empty,
            Element = shape.Element,
            MagicLoss = shape.Kind == SkillHitKind.Magic ? shape.MagicLoss : 0,
            LossLessAccuracy = shape.MagicLossLessAccuracy,
            DefenceKeepColumn = shape.ReducedDefence ? DefenceKeepColumn : string.Empty,
            BaseDefence = shape.BaseDefence,
            Preset = shape.Power.ToString(),
        };
    }

    private static SkillFormula FromArea(AreaShape shape) => new()
    {
        Kind = FormulaKind.Damage,
        Magic = shape.Kind == SkillHitKind.Magic,
        Value = AreaExpression(shape.Power),
        AccuracyColumn = shape.CoefficientIsRatio ? RatioColumn : string.Empty,
        Element = shape.Element,
        MagicLoss = shape.Kind == SkillHitKind.Magic ? shape.MagicLoss : 0,
        LossLessAccuracy = shape.MagicLossLessAccuracy,
        Preset = shape.Power.ToString(),
    };

    public static FormulaExpression AreaExpression(SkillAreaPower power)
    {
        var ratio = new FormulaScale { Kind = FormulaScaleKind.Column, Column = RatioColumn };
        return power switch
        {
            SkillAreaPower.AttackTimesRatio => AttackTimesRatio(),
            SkillAreaPower.MagicPower => new FormulaExpression { Terms = [Column(PowerColumn), Term(FormulaSource.ElementBonus)] },
            SkillAreaPower.CasterLifeAndDefence => new FormulaExpression { Terms = [Term(FormulaSource.Life, 0.1f), Term(FormulaSource.Defence, 0.5)], Scales = [ratio] },
            SkillAreaPower.AttackAndAvoidThreeQuarters => new FormulaExpression { Terms = [Term(FormulaSource.Attack), Term(FormulaSource.Avoid, 16)], Scales = [ratio, new FormulaScale { Kind = FormulaScaleKind.Times, A = 0.75 }] },
            SkillAreaPower.AttackAndDigRatio => new FormulaExpression
            {
                Terms = [Column(RatioColumn), new FormulaTerm { Source = FormulaSource.Dig, Also = [Reference(FormulaSource.Column, SkillAreaShapes.DigRatioColumn)] }],
                Scales = [new FormulaScale { Kind = FormulaScaleKind.Stat, Source = FormulaSource.Attack }],
            },
            SkillAreaPower.CarriedWeight => new FormulaExpression { Terms = [Term(FormulaSource.CarriedWeight)], Scales = [ratio] },
            _ => new FormulaExpression { Terms = [Divided(FormulaSource.Dig, DigShareDivisor), Column(RatioColumn)], WholeTerms = true, Scales = [new FormulaScale { Kind = FormulaScaleKind.Stat, Source = FormulaSource.Attack }] },
        };
    }

    public static (FormulaExpression Value, string AccuracyColumn) PowerExpression(SkillPowerRule rule)
    {
        var ratio = new FormulaScale { Kind = FormulaScaleKind.Column, Column = RatioColumn };
        var apply = SkillFormulaEngine.ApplyRatioColumn;
        var expression = rule switch
        {
            SkillPowerRule.AttackTimesRatio => AttackTimesRatio(),
            SkillPowerRule.DigTimesRatio => new FormulaExpression { Terms = [Term(FormulaSource.Dig, 20), Term(FormulaSource.Constant, 20)], Scales = [ratio] },
            SkillPowerRule.MissingHpTimesRatio => new FormulaExpression { Terms = [Term(FormulaSource.Attack), Divided(FormulaSource.MissingLife, MissingLifeDivisor)], Scales = [ratio] },
            SkillPowerRule.StockTimesRatio => new FormulaExpression { Terms = [Term(FormulaSource.Dig, 8), Term(FormulaSource.Accuracy, 8), Term(FormulaSource.Constant, -392)], Scales = [ratio] },
            SkillPowerRule.AttackAndAvoidThreeQuarters => new FormulaExpression { Terms = [Term(FormulaSource.Attack), Term(FormulaSource.Avoid, 16)], Scales = [ratio, new FormulaScale { Kind = FormulaScaleKind.Times, A = 0.75 }] },
            SkillPowerRule.LuckAndTargetLife => new FormulaExpression { Terms = [Term(FormulaSource.Luck, 8), Term(FormulaSource.TargetMaxLife, TargetLifeShare)], Scales = [ratio] },
            SkillPowerRule.AvoidSixteenfold => new FormulaExpression { Terms = [Term(FormulaSource.Avoid, 16)], Scales = [ratio] },
            SkillPowerRule.AttackAndAvoidHalf => new FormulaExpression { Terms = [Term(FormulaSource.Attack), Term(FormulaSource.Avoid, 16)], Scales = [ratio, new FormulaScale { Kind = FormulaScaleKind.Times, A = 0.5 }] },
            SkillPowerRule.AttackAndLifeEighth => new FormulaExpression { Terms = [new FormulaTerm { Source = FormulaSource.Attack, SinglePrecision = true }, Divided(FormulaSource.Life, LifeEighthDivisor, singlePrecision: true)], SinglePrecision = true, Scales = [ratio] },
            SkillPowerRule.ShadowCopies => new FormulaExpression { Terms = [Term(FormulaSource.Attack), Term(FormulaSource.Dexterity, -24), Term(FormulaSource.Constant, 264)], Scales = [ratio, new FormulaScale { Kind = FormulaScaleKind.Column, Column = CountColumn }] },
            SkillPowerRule.MagicPower => new FormulaExpression { Terms = [Column(PowerColumn), Term(FormulaSource.ElementBonus)] },
            SkillPowerRule.MagicPowerRandomTimes => new FormulaExpression
            {
                Terms = [Column(ThunderPowerColumn), Term(FormulaSource.ElementBonus)],
                Scales = [new FormulaScale { Kind = FormulaScaleKind.Random, A = 1, Column = ThunderCountColumn }],
            },
            SkillPowerRule.AttackDigAndLuck => new FormulaExpression { Terms = [Term(FormulaSource.Attack), Term(FormulaSource.Dig, 16), Term(FormulaSource.Luck, 16)], Scales = [ratio] },
            SkillPowerRule.AttackAndDig => new FormulaExpression { Terms = [Term(FormulaSource.Attack), Term(FormulaSource.Dig, 16)], Scales = [ratio] },
            SkillPowerRule.AttackTimesRatioAndFlat => new FormulaExpression { Terms = [new FormulaTerm { Source = FormulaSource.Attack, Also = [Reference(FormulaSource.Column, RatioColumn)] }, Column(FlatColumn)] },
            SkillPowerRule.AttackWeaponDigAndLife => new FormulaExpression
            {
                Terms = [Term(FormulaSource.Attack), new FormulaTerm { Source = FormulaSource.WeaponDig, Also = [Reference(FormulaSource.Column, RatioColumn)] }, new FormulaTerm { Source = FormulaSource.Life, Also = [Reference(FormulaSource.Column, LifeRatioColumn)] }],
            },
            _ => new FormulaExpression
            {
                Terms = [Divided(FormulaSource.ElementBonus, ElementPercentDivisor, singlePrecision: true), Column(RatioColumn)],
                SinglePrecision = true,
                Scales = [new FormulaScale { Kind = FormulaScaleKind.Stat, Source = FormulaSource.Attack }],
            },
        };
        return (expression, apply);
    }

    private static List<FormulaPreset> Build()
    {
        var presets = new List<FormulaPreset>();
        foreach (var rule in Enum.GetValues<SkillPowerRule>())
        {
            var (value, apply) = PowerExpression(rule);
            var magic = rule is SkillPowerRule.MagicPower or SkillPowerRule.MagicPowerRandomTimes;
            presets.Add(new FormulaPreset(rule.ToString(), FormulaKind.Damage, new SkillFormula
            {
                Kind = FormulaKind.Damage,
                Magic = magic,
                Value = value,
                AccuracyColumn = rule == SkillPowerRule.MagicPowerRandomTimes ? ThunderAccuracyColumn : apply,
                MagicLoss = magic ? SkillHitShapes.MagicLoss : 0,
                Preset = rule.ToString(),
            }));
        }

        presets.Add(new FormulaPreset("Cure", FormulaKind.Heal, CureFormula()));
        presets.Add(new FormulaPreset("FirstAid", FormulaKind.Heal, OriginalOf(SupportSkills.FirstAid)!));
        presets.Add(new FormulaPreset("HeartsGrace", FormulaKind.Heal, OriginalOf(SupportSkills.HeartsGrace)!));
        return presets;
    }
}
