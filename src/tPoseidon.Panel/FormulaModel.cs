using System.Globalization;
using tPoseidon.Core.Game.Progression;
using tPoseidon.Core.Game.Skills;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public enum FormulaPart
{
    Value,
    Duration,
    NextHits,
}

public sealed record FormulaChartRow(int Level, double Original, double Custom, bool HasOriginal, bool HasCustom);

public sealed class FormulaEditorModel
{
    public const int ProfileCount = 4;

    private readonly SkillEditorModel _skills;
    private int _skillId;
    private int _level = SkillFormulaSet.FirstLevel;
    private SkillFormula? _draft;
    private bool _dirty;
    private FormulaDummy _dummy = SkillFormulaPreview.DefaultDummy;

    public FormulaEditorModel(SkillEditorModel skills)
    {
        _skills = skills ?? throw new ArgumentNullException(nameof(skills));
        _skills.Changed += Follow;
    }

    public event Action? Changed;

    public IReadOnlyList<string> IssueLines { get; private set; } = [];

    public int Level => _level;

    public SkillFormula? Draft => _draft;

    public bool Dirty => _dirty;

    public FormulaDummy Dummy => _dummy;

    public SkillEditorSession? Session => _skills.Session;

    public SkillParam2Entry? Skill => _skills.SelectedSkill;

    public int ActionId => Skill?.EsAction ?? 0;

    public IReadOnlyList<FormulaKind> Kinds => Skill is null ? [] : SkillFormulaSupport.KindsFor(ActionId);

    public bool Covered => Kinds.Count > 0;

    public IReadOnlyList<int> Levels
    {
        get
        {
            if (Session is null || Skill is null)
            {
                return [];
            }

            var top = Session.TopLevelOf(Skill.Id);
            return [.. Enumerable.Range(SkillFormulaSet.FirstLevel, Math.Min(top, SkillFormulaSet.MasterLevel - 1)), .. top >= SkillFormulaSet.MasterLevel ? new[] { SkillFormulaSet.MasterLevel } : []];
        }
    }

    public IReadOnlyList<int> CustomLevels => Session is null || Skill is null ? [] : Session.FormulaLevels(Skill.Id);

    public SkillFormula? Stored => Session is null || Skill is null ? null : Session.FormulaOf(Skill.Id, _level);

    public bool UsesCustom => Stored is not null;

    public IReadOnlyList<FormulaPreset> Presets => [.. SkillFormulaPresets.All.Where(preset => _draft is null ? Kinds.Contains(preset.Kind) : preset.Kind == _draft.Kind)];

    public static string LevelLabel(int level) => level == SkillFormulaSet.MasterLevel ? Loc.T(Str.FmMasterLevel) : level.ToString(CultureInfo.InvariantCulture);

    public SkillTableRow? Row(int level, bool original = false) => Session is null || Skill is null ? null : Session.ActionRow(Skill.Id, level, original);

    public IReadOnlyList<string> Columns => Session is null || Skill is null ? [] : Session.NumericColumns(Skill.Id);

    public string Sentence => _draft is null ? string.Empty : FormulaText.Describe(_draft);

    public bool HasOriginalBlocks(FormulaKind kind) => SkillFormulaPresets.OriginalOf(ActionId, kind) is not null;

    public void SelectLevel(int level)
    {
        if (!Levels.Contains(level))
        {
            return;
        }

        _level = level;
        var stored = Stored;
        if (!_dirty && stored is not null)
        {
            _draft = stored;
        }
        else if (!_dirty && _draft is not null)
        {
            _dirty = true;
        }

        Refresh();
    }

    public void StartFromOriginal(FormulaKind kind)
    {
        if (SkillFormulaPresets.OriginalOf(ActionId, kind) is { } original)
        {
            Replace(original with { Preset = string.Empty }, dirty: true);
        }
    }

    public void StartBlank(FormulaKind kind)
    {
        Replace(new SkillFormula { Kind = kind, Value = new FormulaExpression { Terms = [new FormulaTerm { Source = FormulaSource.Constant, Factor = 1 }] } }, dirty: true);
    }

    public void UsePreset(string key)
    {
        if (SkillFormulaPresets.Find(key) is { } preset)
        {
            Replace(preset.Formula with { Preset = string.Empty }, dirty: true);
        }
    }

    public void Discard()
    {
        _draft = Stored;
        _dirty = false;
        Refresh();
    }

    public void Edit(Func<SkillFormula, SkillFormula> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (_draft is null)
        {
            return;
        }

        Replace(change(_draft), dirty: true);
    }

    public void EditPart(FormulaPart part, Func<FormulaExpression, FormulaExpression> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Edit(formula => part switch
        {
            FormulaPart.Value => formula with { Value = change(formula.Value ?? new FormulaExpression()) },
            FormulaPart.NextHits => formula with { NextHits = change(formula.NextHits ?? new FormulaExpression()) },
            _ => formula with { Duration = change(formula.Duration ?? new FormulaExpression()) },
        });
    }

    public void SeparateNextHits(bool separate) =>
        Edit(formula => formula with { NextHits = separate ? formula.NextHits ?? formula.Value ?? new FormulaExpression() : null });

    public bool Apply(IEnumerable<int> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        if (_draft is null || Session is null || Skill is null)
        {
            return false;
        }

        var issues = Session.SetFormula(Skill.Id, levels, _draft);
        IssueLines = [.. issues.Select(Describe)];
        if (issues.Count == 0)
        {
            _dirty = false;
        }

        _skills.Touched();
        Refresh();
        return issues.Count == 0;
    }

    public bool ApplyHere() => Apply([_level]);

    public bool ApplyAll() => Apply(Levels);

    public bool CopyToNext()
    {
        var next = Levels.Where(level => level > _level).DefaultIfEmpty(0).Min();
        return next != 0 && Apply([_level, next]);
    }

    public void UseOriginal(bool all)
    {
        if (Session is null || Skill is null)
        {
            return;
        }

        Session.ClearFormula(Skill.Id, all ? Levels : [_level]);
        _draft = Stored;
        _dirty = false;
        _skills.Touched();
        Refresh();
    }

    public void SetDummy(FormulaSource source, double value)
    {
        var attacker = _dummy.Attacker;
        var target = _dummy.Target;
        var whole = (long)Math.Clamp(Math.Truncate(value), 0, 1_000_000_000);
        switch (source)
        {
            case FormulaSource.Attack: attacker = attacker with { Ap = whole }; break;
            case FormulaSource.MagicAttack: attacker = attacker with { Ma = whole }; break;
            case FormulaSource.Accuracy: attacker = attacker with { Ac = whole }; break;
            case FormulaSource.Luck: attacker = attacker with { Lk = whole }; break;
            case FormulaSource.Dig: attacker = attacker with { Da = whole }; break;
            case FormulaSource.Avoid: attacker = attacker with { Hv = whole }; break;
            case FormulaSource.Dexterity: attacker = attacker with { Dx = whole }; break;
            case FormulaSource.Defence: attacker = attacker with { Dp = whole }; break;
            case FormulaSource.Level: attacker = attacker with { Level = (int)Math.Clamp(whole, 1, 999) }; break;
            case FormulaSource.Life: attacker = attacker with { Hp = whole }; break;
            case FormulaSource.MaxLife: attacker = attacker with { MaxHp = whole }; break;
            case FormulaSource.CarriedWeight: attacker = attacker with { Weight = whole }; break;
            case FormulaSource.WeaponDig: attacker = attacker with { WeaponDa = whole }; break;
            case FormulaSource.ElementBonus: attacker = attacker with { ElementBonus = whole }; break;
            case FormulaSource.TargetMaxLife: target = target with { MaxHp = whole }; break;
            case FormulaSource.TargetLife: target = target with { Hp = whole }; break;
            case FormulaSource.TargetLevel: target = target with { Level = (int)Math.Clamp(whole, 1, 999) }; break;
            case FormulaSource.TargetDefence: target = target with { Dp = whole, BaseDp = whole }; break;
            case FormulaSource.TargetMagicDefence: target = target with { Md = whole }; break;
            case FormulaSource.TargetAvoid: target = target with { Hv = whole }; break;
            case FormulaSource.TargetLuck: target = target with { Lk = whole }; break;
            default: return;
        }

        _dummy = new FormulaDummy(attacker, target);
        Raise();
    }

    public void SetResist(int percent)
    {
        _dummy = _dummy with { Target = _dummy.Target with { Resist = Math.Clamp(percent, 0, 200) } };
        Raise();
    }

    public double DummyValue(FormulaSource source)
    {
        var attacker = _dummy.Attacker;
        var target = _dummy.Target;
        return source switch
        {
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
            FormulaSource.CarriedWeight => attacker.Weight,
            FormulaSource.WeaponDig => attacker.WeaponDa,
            FormulaSource.ElementBonus => attacker.ElementBonus,
            FormulaSource.TargetMaxLife => target.MaxHp,
            FormulaSource.TargetLife => target.Hp,
            FormulaSource.TargetLevel => target.Level,
            FormulaSource.TargetDefence => target.Dp,
            FormulaSource.TargetMagicDefence => target.Md,
            FormulaSource.TargetAvoid => target.Hv,
            FormulaSource.TargetLuck => target.Lk,
            _ => 0,
        };
    }

    public void FillProfile(int type, int level)
    {
        var weights = StatGrowth.WeightsOfType(Math.Clamp(type, 0, ProfileCount - 1));
        level = Math.Clamp(level, 1, 999);
        var maxLife = 200L + level * 60L;
        var attacker = new SkillAttacker(
            20L + level * weights[0] * 6, 20L + level * weights[2] * 4, 20L + level * weights[1] * 6, 10L + level * weights[3] * 3, level,
            10L + level * 2, maxLife, maxLife, 10L + level * weights[2] * 3, 5L + level / 4, 20L + level * 5L, 0, 0f, 0, 0);
        _dummy = _dummy with { Attacker = attacker };
        Raise();
    }

    public FormulaNumbers? Original(FormulaKind kind) => OriginalAt(_level, kind);

    public FormulaNumbers? CurrentCustom() => _draft is null ? null : CustomAt(_level, _draft);

    public IReadOnlyList<FormulaChartRow> Chart(FormulaKind kind)
    {
        var rows = new List<FormulaChartRow>();
        if (Session is null || Skill is null)
        {
            return rows;
        }

        foreach (var level in Levels)
        {
            var original = OriginalAt(level, kind);
            var stored = Session.FormulaOf(Skill.Id, level);
            var custom = stored is not null && stored.Kind == kind ? CustomAt(level, stored) : original;
            rows.Add(new FormulaChartRow(level, Metric(original, kind), Metric(custom, kind), original is not null, stored is not null && stored.Kind == kind));
        }

        return rows;
    }

    public static double Metric(FormulaNumbers? numbers, FormulaKind kind) => numbers is null ? 0 : kind switch
    {
        FormulaKind.Damage => numbers.Normal,
        FormulaKind.Heal => numbers.Heal,
        _ => numbers.Amount,
    };

    public static string Describe(FormulaIssue issue) => issue.Code switch
    {
        FormulaIssueCode.NoTerms or FormulaIssueCode.NoValue => Loc.T(Str.FmIssueNoTerms),
        FormulaIssueCode.TooManyParts => Loc.F(Str.FmIssueTooMany, SkillFormulaJson.MaxParts),
        FormulaIssueCode.NotFinite or FormulaIssueCode.TooLarge => Loc.T(Str.FmIssueNumber),
        FormulaIssueCode.RandomRange => Loc.T(Str.FmIssueRandom),
        FormulaIssueCode.PierceRange => Loc.T(Str.FmIssuePierce),
        FormulaIssueCode.AccuracyRange => Loc.T(Str.FmIssueAccuracy),
        FormulaIssueCode.ColumnMissing => Loc.T(Str.FmIssueColumn),
        FormulaIssueCode.FloorAboveCap => Loc.T(Str.FmIssueFloor),
        FormulaIssueCode.ElementUnknown => Loc.T(Str.FmIssueElement),
        _ => Loc.T(Str.FmIssueLoss),
    };

    public static bool TryNumber(string? text, out double value) =>
        double.TryParse((text ?? string.Empty).Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private FormulaNumbers? OriginalAt(int level, FormulaKind kind) =>
        Row(level, original: true) is { } row ? SkillFormulaPreview.Original(ActionId, kind, row, _dummy) : null;

    private FormulaNumbers? CustomAt(int level, SkillFormula formula) =>
        Row(level) is { } row ? SkillFormulaPreview.Custom(ActionId, formula, row, _dummy) : null;

    private void Replace(SkillFormula formula, bool dirty)
    {
        _draft = formula;
        _dirty = dirty;
        IssueLines = [];
        Raise();
    }

    private void Follow()
    {
        var id = Skill?.Id ?? 0;
        if (id != _skillId)
        {
            _skillId = id;
            _level = SkillFormulaSet.FirstLevel;
            _draft = Stored;
            _dirty = false;
            IssueLines = [];
        }
        else if (!_dirty)
        {
            _draft = Stored;
        }

        Changed?.Invoke();
    }

    private void Refresh()
    {
        Raise();
    }

    private void Raise() => Changed?.Invoke();
}
