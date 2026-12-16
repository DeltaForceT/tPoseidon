using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace tPoseidon.Core.LibConfig;

public enum FormulaKind
{
    Damage,
    Heal,
    Buff,
}

public enum FormulaSource
{
    Constant,
    Attack,
    MagicAttack,
    Accuracy,
    Luck,
    Dig,
    Avoid,
    Dexterity,
    Defence,
    Level,
    Life,
    MaxLife,
    MissingLife,
    CarriedWeight,
    WeaponDig,
    ElementBonus,
    TargetMaxLife,
    TargetLife,
    TargetMissingLife,
    TargetLevel,
    TargetDefence,
    TargetMagicDefence,
    TargetAvoid,
    TargetLuck,
    Column,
    HitNumber,
    LearnedLevel,
}

public enum FormulaScaleKind
{
    Times,
    PerLevel,
    Random,
    Column,
    Stat,
}

public enum FormulaSubject
{
    CasterLifePercent,
    TargetLifePercent,
    CasterLevel,
    TargetLevel,
    LevelAdvantage,
}

public enum FormulaCompare
{
    Below,
    AtMost,
    Above,
    AtLeast,
}

public enum FormulaEffect
{
    Times,
    Plus,
}

public sealed record FormulaRef
{
    public FormulaSource Source { get; init; }

    public string Column { get; init; } = string.Empty;

    public double? Max { get; init; }
}

public sealed record FormulaTerm
{
    public const int MaxFactors = 3;

    public FormulaSource Source { get; init; }

    public string Column { get; init; } = string.Empty;

    public double? Max { get; init; }

    public double Factor { get; init; } = 1d;

    public double? Divisor { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SinglePrecision { get; init; }

    public IReadOnlyList<FormulaRef> Also { get; init; } = [];

    [JsonIgnore]
    public IEnumerable<FormulaRef> Factors => new[] { new FormulaRef { Source = Source, Column = Column, Max = Max } }.Concat(Also);
}

public sealed record FormulaScale
{
    public FormulaScaleKind Kind { get; init; }

    public string Column { get; init; } = string.Empty;

    public FormulaSource Source { get; init; }

    public double A { get; init; } = 1d;

    public double B { get; init; }
}

public sealed record FormulaCondition
{
    public FormulaSubject Subject { get; init; }

    public FormulaCompare Compare { get; init; }

    public double Threshold { get; init; }

    public FormulaEffect Effect { get; init; }

    public double Amount { get; init; } = 1d;
}

public sealed record FormulaExpression
{
    public IReadOnlyList<FormulaTerm> Terms { get; init; } = [];

    public IReadOnlyList<FormulaScale> Scales { get; init; } = [];

    public IReadOnlyList<FormulaCondition> Conditions { get; init; } = [];

    public bool WholeTerms { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SinglePrecision { get; init; }

    public double? Floor { get; init; }

    public double? Cap { get; init; }

    [JsonIgnore]
    public bool IsEmpty => Terms.Count == 0;
}

public sealed record SkillFormula
{
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;

    public FormulaKind Kind { get; init; }

    public bool Magic { get; init; }

    public FormulaExpression? Value { get; init; }

    public FormulaExpression? NextHits { get; init; }

    public FormulaExpression? Duration { get; init; }

    public bool MagicWhenElement { get; init; }

    public int? MagicElement { get; init; }

    public double? Accuracy { get; init; }

    public string AccuracyColumn { get; init; } = string.Empty;

    public string DefenceKeepColumn { get; init; } = string.Empty;

    public bool BaseDefence { get; init; }

    public bool LossLessAccuracy { get; init; }

    public int? Element { get; init; }

    public int DefencePierce { get; init; }

    public int MagicLoss { get; init; }

    public bool AlwaysHits { get; init; }

    public string Preset { get; init; } = string.Empty;
}

public enum FormulaIssueCode
{
    NoValue,
    NoTerms,
    TooManyParts,
    NotFinite,
    RandomRange,
    PierceRange,
    AccuracyRange,
    ColumnMissing,
    FloorAboveCap,
    ElementUnknown,
    MagicLossRange,
    TooLarge,
}

public sealed record FormulaIssue(FormulaIssueCode Code, string Detail);

public static class SkillFormulaJson
{
    public const int MaxParts = 16;

    public const double MaxMagnitude = 1_000_000_000d;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static string Write(SkillFormula formula)
    {
        ArgumentNullException.ThrowIfNull(formula);
        return JsonSerializer.Serialize(formula, Options);
    }

    public static SkillFormula? Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            var formula = JsonSerializer.Deserialize<SkillFormula>(text, Options);
            return formula is not null && Check(formula).Count == 0 ? formula : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static IReadOnlyList<FormulaIssue> Check(SkillFormula formula)
    {
        ArgumentNullException.ThrowIfNull(formula);
        var issues = new List<FormulaIssue>();
        if (formula.Kind != FormulaKind.Buff && (formula.Value is null || formula.Value.IsEmpty))
        {
            issues.Add(new FormulaIssue(FormulaIssueCode.NoTerms, string.Empty));
        }

        if (formula.Kind == FormulaKind.Buff && (formula.Value is null || formula.Value.IsEmpty) && (formula.Duration is null || formula.Duration.IsEmpty))
        {
            issues.Add(new FormulaIssue(FormulaIssueCode.NoValue, string.Empty));
        }

        if (formula.Value is { } value)
        {
            Check(value, issues);
        }

        if (formula.Duration is { } duration)
        {
            Check(duration, issues);
        }

        if (formula.NextHits is { } nextHits)
        {
            Check(nextHits, issues);
        }

        if (formula.MagicElement is { } magicElement && !SkillFormulaElements.IsKnown(magicElement))
        {
            issues.Add(new FormulaIssue(FormulaIssueCode.ElementUnknown, magicElement.ToString(CultureInfo.InvariantCulture)));
        }

        if (formula.Accuracy is { } accuracy && (!double.IsFinite(accuracy) || accuracy < 0d || accuracy > 10d))
        {
            issues.Add(new FormulaIssue(FormulaIssueCode.AccuracyRange, accuracy.ToString(CultureInfo.InvariantCulture)));
        }

        if (formula.DefencePierce is < 0 or > 100)
        {
            issues.Add(new FormulaIssue(FormulaIssueCode.PierceRange, formula.DefencePierce.ToString(CultureInfo.InvariantCulture)));
        }

        if (formula.MagicLoss is < 0 or > 1000)
        {
            issues.Add(new FormulaIssue(FormulaIssueCode.MagicLossRange, formula.MagicLoss.ToString(CultureInfo.InvariantCulture)));
        }

        if (formula.Element is { } element && !SkillFormulaElements.IsKnown(element))
        {
            issues.Add(new FormulaIssue(FormulaIssueCode.ElementUnknown, element.ToString(CultureInfo.InvariantCulture)));
        }

        return issues;
    }

    private static void Check(FormulaExpression expression, List<FormulaIssue> issues)
    {
        if (expression.Terms.Count + expression.Scales.Count + expression.Conditions.Count > MaxParts)
        {
            issues.Add(new FormulaIssue(FormulaIssueCode.TooManyParts, MaxParts.ToString(CultureInfo.InvariantCulture)));
        }

        foreach (var term in expression.Terms)
        {
            Finite(term.Factor, issues);
            if (term.Divisor is { } divisor)
            {
                Finite(divisor, issues);
                if (divisor == 0d)
                {
                    issues.Add(new FormulaIssue(FormulaIssueCode.NotFinite, string.Empty));
                }
            }

            if (term.Also.Count >= FormulaTerm.MaxFactors)
            {
                issues.Add(new FormulaIssue(FormulaIssueCode.TooManyParts, FormulaTerm.MaxFactors.ToString(CultureInfo.InvariantCulture)));
            }

            foreach (var factor in term.Factors)
            {
                if (factor.Source is FormulaSource.Column or FormulaSource.LearnedLevel && string.IsNullOrWhiteSpace(factor.Column))
                {
                    issues.Add(new FormulaIssue(FormulaIssueCode.ColumnMissing, string.Empty));
                }

                if (factor.Max is { } max)
                {
                    Finite(max, issues);
                }
            }
        }

        foreach (var scale in expression.Scales)
        {
            Finite(scale.A, issues);
            Finite(scale.B, issues);
            if ((scale.Kind == FormulaScaleKind.Column || scale.Kind == FormulaScaleKind.Stat && scale.Source is FormulaSource.Column or FormulaSource.LearnedLevel) && string.IsNullOrWhiteSpace(scale.Column))
            {
                issues.Add(new FormulaIssue(FormulaIssueCode.ColumnMissing, string.Empty));
            }

            if (scale.Kind == FormulaScaleKind.Random && string.IsNullOrEmpty(scale.Column) && scale.A > scale.B)
            {
                issues.Add(new FormulaIssue(FormulaIssueCode.RandomRange, scale.A.ToString(CultureInfo.InvariantCulture) + ".." + scale.B.ToString(CultureInfo.InvariantCulture)));
            }
        }

        foreach (var condition in expression.Conditions)
        {
            Finite(condition.Threshold, issues);
            Finite(condition.Amount, issues);
        }

        if (expression.Floor is { } floor)
        {
            Finite(floor, issues);
        }

        if (expression.Cap is { } cap)
        {
            Finite(cap, issues);
            if (expression.Floor is { } low && low > cap)
            {
                issues.Add(new FormulaIssue(FormulaIssueCode.FloorAboveCap, low.ToString(CultureInfo.InvariantCulture) + " > " + cap.ToString(CultureInfo.InvariantCulture)));
            }
        }
    }

    private static void Finite(double number, List<FormulaIssue> issues)
    {
        if (!double.IsFinite(number))
        {
            issues.Add(new FormulaIssue(FormulaIssueCode.NotFinite, string.Empty));
        }
        else if (Math.Abs(number) > MaxMagnitude)
        {
            issues.Add(new FormulaIssue(FormulaIssueCode.TooLarge, number.ToString(CultureInfo.InvariantCulture)));
        }
    }
}

public static class SkillFormulaElements
{
    public static readonly IReadOnlyList<int> All = [0, 1, 2, 4, 8, 0x10, 0x20, 0x40, 0x80, 0x100, 0x400];

    public static bool IsKnown(int element) => All.Contains(element);
}

public sealed class SkillFormulaSet
{
    public const string Table = "SkillFormula";

    public const string LevelPrefix = "L";

    public const int FirstLevel = 1;

    public const int MasterLevel = 11;

    private readonly Dictionary<int, SortedDictionary<int, SkillFormula>> _byTarget = [];

    public static SkillFormulaSet Empty { get; } = new();

    public int Count => _byTarget.Values.Sum(levels => levels.Count);

    public IEnumerable<int> SkillIds => _byTarget.Keys;

    public static string Field(int level) => LevelPrefix + level.ToString(CultureInfo.InvariantCulture);

    public static bool TryLevel(string field, out int level)
    {
        level = 0;
        return field.StartsWith(LevelPrefix, StringComparison.Ordinal)
            && int.TryParse(field.AsSpan(LevelPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out level)
            && level is >= FirstLevel and <= MasterLevel;
    }

    public static SkillFormulaSet From(OverridePack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        var set = new SkillFormulaSet();
        if (!pack.Enabled)
        {
            return set;
        }

        foreach (var cell in pack.Cells.Where(cell => string.Equals(cell.Table, Table, StringComparison.Ordinal)))
        {
            if (int.TryParse(cell.Row, NumberStyles.None, CultureInfo.InvariantCulture, out var skillId)
                && TryLevel(cell.Field, out var level)
                && SkillFormulaJson.Read(cell.Value) is { } formula)
            {
                set.Add(skillId, level, formula);
            }
        }

        return set;
    }

    public SkillFormula? Find(int skillId, int level) =>
        _byTarget.TryGetValue(skillId, out var levels) && levels.TryGetValue(level, out var formula) ? formula : null;

    public IReadOnlyDictionary<int, SkillFormula> LevelsOf(int skillId) =>
        _byTarget.TryGetValue(skillId, out var levels) ? levels : new Dictionary<int, SkillFormula>();

    private void Add(int skillId, int level, SkillFormula formula)
    {
        if (!_byTarget.TryGetValue(skillId, out var levels))
        {
            levels = [];
            _byTarget[skillId] = levels;
        }

        levels[level] = formula;
    }
}
