using System.Globalization;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public static class FormulaText
{
    private static readonly Dictionary<string, Str> Keys = Enum.GetValues<Str>().ToDictionary(key => key.ToString(), StringComparer.Ordinal);

    public static string Source(FormulaSource source, string column = "") =>
        source == FormulaSource.Column && column.Length > 0 ? Loc.F(Str.FmSrcColumnNamed, column)
        : source == FormulaSource.LearnedLevel && column.Length > 0 ? Loc.F(Str.FmSrcLearnedNamed, column)
        : Name("FmSrc", source.ToString());

    public static string Scale(FormulaScaleKind kind) => Name("FmScale", kind.ToString());

    public static string Subject(FormulaSubject subject) => Name("FmSubject", subject.ToString());

    public static string Compare(FormulaCompare compare) => Name("FmCompare", compare.ToString());

    public static string Effect(FormulaEffect effect) => Name("FmEffect", effect.ToString());

    public static string Kind(FormulaKind kind) => Name("FmKind", kind.ToString());

    public static string Element(int element) => Name("FmElement", element.ToString(CultureInfo.InvariantCulture));

    public static string Number(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

    public static string Term(FormulaTerm term)
    {
        var parts = term.Factors.Select(factor => FactorText(factor)).ToList();
        string text;
        if (term.Source == FormulaSource.Constant && term.Also.Count == 0)
        {
            text = Number(term.Factor);
        }
        else
        {
            var product = string.Join(" x ", parts);
            text = Math.Abs(term.Factor - 1d) < 1e-12 ? product : Number(term.Factor) + " x " + product;
        }

        if (term.Divisor is { } divisor)
        {
            text = Loc.F(Str.FmSayDivided, text, Number(divisor));
        }

        return term.SinglePrecision ? Loc.F(Str.FmSaySingle, text) : text;
    }

    public static string Expression(FormulaExpression expression)
    {
        if (expression.Terms.Count == 0)
        {
            return Loc.T(Str.FmSayNothing);
        }

        var text = string.Join(" + ", expression.Terms.Select(Term)).Replace("+ -", "- ", StringComparison.Ordinal);
        if (expression.SinglePrecision)
        {
            text = Loc.F(Str.FmSaySingle, text);
        }

        if (expression.WholeTerms)
        {
            text = Loc.F(Str.FmSayWhole, text);
        }

        foreach (var scale in expression.Scales)
        {
            text = Loc.F(Str.FmSayScaled, "(" + text + ")", ScaleText(scale));
        }

        foreach (var condition in expression.Conditions)
        {
            text += " " + Loc.F(Str.FmSayWhen, Subject(condition.Subject), Compare(condition.Compare), Number(condition.Threshold), Effect(condition.Effect), Number(condition.Amount));
        }

        if (expression.Floor is { } floor)
        {
            text += " " + Loc.F(Str.FmSayFloor, Number(floor));
        }

        if (expression.Cap is { } cap)
        {
            text += " " + Loc.F(Str.FmSayCap, Number(cap));
        }

        return text;
    }

    public static string Describe(SkillFormula formula)
    {
        ArgumentNullException.ThrowIfNull(formula);
        var value = formula.Value is { } expression ? Expression(expression) : Loc.T(Str.FmSayOriginalValue);
        var lines = new List<string>();
        switch (formula.Kind)
        {
            case FormulaKind.Damage:
                lines.Add(Loc.F(Str.FmSayDamage, Loc.T(formula.Magic ? Str.FmSayMagic : Str.FmSayPhysical), value));
                if (formula.NextHits is { IsEmpty: false } next)
                {
                    lines.Add(Loc.F(Str.FmSayNext, Expression(next)));
                }

                if (formula.MagicWhenElement)
                {
                    lines.Add(Loc.T(Str.FmSayMagicWhenElement));
                }

                if (formula.Element is { } element)
                {
                    lines.Add(Loc.F(Str.FmSayElement, Element(element)));
                }

                if (formula.DefencePierce > 0)
                {
                    lines.Add(Loc.F(Str.FmSayPierce, formula.DefencePierce));
                }

                if (formula.Accuracy is { } accuracy)
                {
                    lines.Add(Loc.F(Str.FmSayAccuracy, Number(accuracy)));
                }

                if (formula.AlwaysHits)
                {
                    lines.Add(Loc.T(Str.FmSayNeverMisses));
                }

                break;
            case FormulaKind.Heal:
                lines.Add(Loc.F(Str.FmSayHeal, value));
                break;
            default:
                lines.Add(Loc.F(Str.FmSayBuff, formula.Value is { IsEmpty: false } ? value : Loc.T(Str.FmSayOriginalValue)));
                lines.Add(Loc.F(Str.FmSayDuration, formula.Duration is { IsEmpty: false } duration ? Expression(duration) : Loc.T(Str.FmSayOriginalValue)));
                break;
        }

        return string.Join(' ', lines);
    }

    private static string FactorText(FormulaRef factor)
    {
        var text = Source(factor.Source, factor.Column);
        return factor.Max is { } max ? Loc.F(Str.FmSayAtMostOf, text, Number(max)) : text;
    }

    private static string ScaleText(FormulaScale scale) => scale.Kind switch
    {
        FormulaScaleKind.Times => Loc.F(Str.FmSayTimes, Number(scale.A)),
        FormulaScaleKind.PerLevel => Loc.F(Str.FmSayPerLevel, Number(scale.A), Number(scale.B)),
        FormulaScaleKind.Column => Loc.F(Str.FmSayColumn, Number(scale.A), scale.Column),
        FormulaScaleKind.Stat => Loc.F(Str.FmSayStat, Number(scale.A), Source(scale.Source, scale.Column)),
        _ => string.IsNullOrEmpty(scale.Column) ? Loc.F(Str.FmSayRandom, Number(scale.A), Number(scale.B)) : Loc.F(Str.FmSayRandomColumn, Number(scale.A), scale.Column),
    };

    private static string Name(string prefix, string value) =>
        Keys.TryGetValue(prefix + value, out var key) ? Loc.T(key) : prefix + value;
}
