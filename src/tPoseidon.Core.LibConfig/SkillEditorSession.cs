using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public enum SkillTableKind
{
    Invocation,
    Action,
}

public sealed record SkillDiffEntry(string Table, int Level, string Field, string Original, string Changed, int UsedBy);

public sealed record SkillIcon(string File, int Bundle);

public sealed record SkillListItem(int Id, string Name, int Type, string InvocationTable, string ActionTable, int MaxLevel, bool HasChanges, IReadOnlyList<string>? Jobs = null);

public sealed record SkillMasterView(int SkillId, int ItemId, int ItemCount, int OriginalItemId, int OriginalItemCount, bool Changed);

public sealed class SkillTableView
{
    internal SkillTableView(string name, SkillTableKind kind, IReadOnlyList<CellColumn> columns, SortedDictionary<int, IReadOnlyDictionary<string, string>> rows, IReadOnlyList<int> usedBy, int otherUsers)
    {
        Name = name;
        Kind = kind;
        Columns = columns;
        Rows = rows;
        UsedBy = usedBy;
        OtherUsers = otherUsers;
    }

    public string Name { get; }

    public SkillTableKind Kind { get; }

    public IReadOnlyList<CellColumn> Columns { get; }

    public IReadOnlyList<int> Levels => [.. Rows.Keys];

    internal SortedDictionary<int, IReadOnlyDictionary<string, string>> Rows { get; }

    public IReadOnlyList<int> UsedBy { get; }

    public int OtherUsers { get; }

    public int UserCount => UsedBy.Count + OtherUsers;

    public bool IsShared => UserCount > 1;

    public IEnumerable<CellColumn> EditableColumns => Columns.Where(column => column.Editable);

    public CellColumn? Column(string name) => Columns.FirstOrDefault(column => string.Equals(column.Name, name, StringComparison.Ordinal));
}

public sealed partial class SkillEditorSession
{
    public const int FirstLevel = 1;

    public const int LastLevel = 11;

    public const string IconTable = SkillTable;

    public const string IconFileField = "FileName";

    public const string IconBundleField = "BundleNum";

    private const int UndoDepth = 200;

    private readonly LibConfigXmlReader _baseline;

    private readonly TranslationOverrides _names;

    private readonly List<SkillParam2Entry> _skills;

    private readonly Dictionary<int, IReadOnlyList<string>> _jobs = [];

    private readonly SortedDictionary<int, SkillMasterEntry> _masters = [];

    private readonly SortedSet<string> _jobNames = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<int, SkillParam2Entry> _byId = [];

    private readonly Dictionary<string, SkillTableView> _tables = new(StringComparer.Ordinal);

    private readonly Dictionary<string, SortedDictionary<int, IReadOnlyDictionary<string, string>>> _rows = new(StringComparer.Ordinal);

    private readonly TableUsage<int> _usage = new();

    private readonly Dictionary<(SkillTableKind Kind, string Column), (double Min, double Max)> _observed = [];

    private readonly List<OverridePack> _undo = [];

    private readonly List<OverridePack> _redo = [];

    private OverridePack _draft;

    public SkillEditorSession(LibConfigXmlReader baseline, OverridePack? pack = null)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        _baseline = baseline.WithSkillOverrides(PackOverrides.None).WithItemOverrides(PackOverrides.None);
        _names = baseline.Overrides;
        _draft = pack?.Clone() ?? new OverridePack();
        _skills = [.. _baseline.LoadSkillParam2().OrderBy(skill => skill.Id)];
        foreach (var skill in _skills)
        {
            _byId[skill.Id] = skill;
            _usage.Add(skill.EsaiiTable, skill.Id);
            _usage.Add(skill.EsaTable, skill.Id);
        }

        foreach (var rune in _baseline.LoadRuneSkills())
        {
            _usage.AddOther(rune.EsaiiTable);
            _usage.AddOther(rune.EsaTable);
        }

        LoadJobs();
        foreach (var master in _baseline.LoadSkillMasterInfo())
        {
            _masters.TryAdd(master.SkillId, master);
        }

        Load(_baseline.LoadSkillInvocationRows());
        Load(_baseline.LoadSkillActionRows());
        Observe(SkillTableKind.Invocation, _baseline.LoadSkillInvocationRows());
        Observe(SkillTableKind.Action, _baseline.LoadSkillActionRows());
    }

    public IReadOnlyList<SkillParam2Entry> Skills => _skills;

    public OverridePack Pack => _draft;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public int ChangeCount => _draft.Count;

    public SkillParam2Entry? Find(int skillId) => _byId.GetValueOrDefault(skillId);

    public string NameOf(int skillId) => _byId.TryGetValue(skillId, out var skill) ? NameOf(skill) : string.Empty;

    public string NameOf(SkillParam2Entry skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        return LookName(skill);
    }

    public IReadOnlyList<string> JobNames => [.. _jobNames];

    public IReadOnlyList<string> JobsOf(int skillId) => _jobs.TryGetValue(skillId, out var jobs) ? jobs : [];

    public IReadOnlyList<SkillListItem> Search(string? query, int? type = null, bool changedOnly = false, string? job = null)
    {
        var terms = (query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var found = new List<SkillListItem>();
        foreach (var skill in _skills)
        {
            if (type is { } wanted && skill.Type != wanted)
            {
                continue;
            }

            var name = NameOf(skill);
            if (!terms.All(term => Matches(skill, name, term)))
            {
                continue;
            }

            var jobs = JobsOf(skill.Id);
            if (!string.IsNullOrEmpty(job) && !SkillJobs.Matches(jobs, job))
            {
                continue;
            }

            var changed = HasChanges(skill);
            if (changedOnly && !changed)
            {
                continue;
            }

            found.Add(new SkillListItem(skill.Id, name, skill.Type, skill.EsaiiTable, skill.EsaTable, skill.MaxSkillLevel, changed, jobs));
        }

        return found;
    }

    public IReadOnlyList<int> Types => [.. _skills.Select(skill => skill.Type).Distinct().Order()];

    public SkillTableView? Table(string name)
    {
        if (string.IsNullOrEmpty(name) || !_rows.TryGetValue(name, out var rows))
        {
            return null;
        }

        if (_tables.TryGetValue(name, out var known))
        {
            return known;
        }

        var kind = name.StartsWith("ESAII_", StringComparison.Ordinal) ? SkillTableKind.Invocation : SkillTableKind.Action;
        var columns = _baseline.LoadTableFields(name).Select(field => new CellColumn(field.Name, field.DataType, field.IsKey)).ToList();
        var view = new SkillTableView(name, kind, columns, rows, _usage.Users(name), _usage.OtherUsers(name));
        _tables[name] = view;
        return view;
    }

    public SkillTableView? InvocationOf(int skillId) => _byId.TryGetValue(skillId, out var skill) ? Table(skill.EsaiiTable) : null;

    public SkillTableView? ActionOf(int skillId) => _byId.TryGetValue(skillId, out var skill) ? Table(skill.EsaTable) : null;

    public string Original(string table, int level, string field) =>
        table == SkillTable ? LookOriginal(level, field) : _rows.TryGetValue(table, out var rows) && rows.TryGetValue(level, out var row) && row.TryGetValue(field, out var value) ? value : string.Empty;

    public string Value(string table, int level, string field) =>
        _draft.TryGet(table, Key(level), field, out var changed) ? changed : Original(table, level, field);

    public bool IsChanged(string table, int level, string field) => _draft.Has(table, Key(level), field);

    public bool HasChanges(SkillParam2Entry skill) =>
        _draft.Cells.Any(cell => cell.Table == skill.EsaiiTable || cell.Table == skill.EsaTable || OwnCell(cell, skill.Id));

    public SkillIcon IconOf(int skillId)
    {
        var skill = _byId.GetValueOrDefault(skillId);
        var file = _draft.TryGet(IconTable, Key(skillId), IconFileField, out var changedFile) ? changedFile : skill?.IconFile ?? string.Empty;
        var bundle = _draft.TryGet(IconTable, Key(skillId), IconBundleField, out var changedBundle) && int.TryParse(changedBundle, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : skill?.IconBundle ?? 0;
        return new SkillIcon(file.Trim(), bundle);
    }

    public IReadOnlyList<(string File, int Bundle)> IconRefs() => [.. _skills.Where(skill => skill.IconFile.Trim().Length > 0).Select(skill => (skill.IconFile.Trim(), skill.IconBundle))];

    public SkillIcon OriginalIconOf(int skillId) => _byId.TryGetValue(skillId, out var skill) ? new SkillIcon(skill.IconFile, skill.IconBundle) : new SkillIcon(string.Empty, 0);

    public bool IconChanged(int skillId) => _draft.Has(IconTable, Key(skillId), IconFileField) || _draft.Has(IconTable, Key(skillId), IconBundleField);

    public CellSetResult SetIcon(int skillId, string file, int bundle)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (!_byId.TryGetValue(skillId, out var skill))
        {
            return Rejected(CellIssueCode.NotEditable, Key(skillId));
        }

        var text = file.Trim();
        if (text.Length == 0 || text.Contains("]]>", StringComparison.Ordinal) || text.Any(char.IsControl) || bundle < 0)
        {
            return Rejected(CellIssueCode.NotText, text);
        }

        var before = _draft.Clone();
        WriteIcon(skill, IconFileField, text, skill.IconFile);
        WriteIcon(skill, IconBundleField, bundle.ToString(CultureInfo.InvariantCulture), skill.IconBundle.ToString(CultureInfo.InvariantCulture));
        Remember(before);
        return new CellSetResult(true, text, []);
    }

    public bool RevertIcon(int skillId)
    {
        if (!IconChanged(skillId))
        {
            return false;
        }

        var before = _draft.Clone();
        _draft.Remove(IconTable, Key(skillId), IconFileField);
        _draft.Remove(IconTable, Key(skillId), IconBundleField);
        Remember(before);
        return true;
    }

    private void WriteIcon(SkillParam2Entry skill, string field, string value, string original)
    {
        if (string.Equals(value, original, StringComparison.Ordinal))
        {
            _draft.Remove(IconTable, Key(skill.Id), field);
            return;
        }

        _draft.SetOriginal(IconTable, Key(skill.Id), field, original);
        _draft.Set(IconTable, Key(skill.Id), field, value);
    }

    public bool TableChanged(string table) => _draft.Cells.Any(cell => cell.Table == table);

    public IReadOnlyList<CellIssue> Check(string table, int level, string field, string text) => Evaluate(table, level, field, text).Issues;

    public CellSetResult Set(string table, int level, string field, string text)
    {
        var result = Evaluate(table, level, field, text);
        if (result.Errors.Count > 0)
        {
            return result;
        }

        var before = _draft.Clone();
        Write(table, level, field, result.Value);
        Remember(before);
        return result with { Stored = true };
    }

    public CellSetResult Scale(string table, string field, double percent, IEnumerable<int>? levels = null)
    {
        var plan = Plan(table, field, levels, (level, current) => current * percent / 100.0);
        return Commit(table, field, plan);
    }

    public CellSetResult FillBetween(string table, string field, string first, string last, int from = FirstLevel, int to = LastLevel)
    {
        var view = Table(table);
        var column = view?.Column(field);
        if (view is null || column is null || !column.Editable)
        {
            return Rejected(CellIssueCode.NotEditable, field);
        }

        if (!CellValidator.TryNumber(first, out var low) || !CellValidator.TryNumber(last, out var high) || to <= from)
        {
            return Rejected(CellIssueCode.NotANumber, first + " / " + last);
        }

        var plan = Plan(table, field, view.Rows.Keys.Where(level => level >= from && level <= to), (level, _) => low + (high - low) * (level - from) / (to - from));
        return Commit(table, field, plan);
    }

    public bool Undo()
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        _redo.Add(_draft);
        _draft = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0)
        {
            return false;
        }

        _undo.Add(_draft);
        _draft = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        return true;
    }

    public bool RevertCell(string table, int level, string field)
    {
        if (!_draft.Has(table, Key(level), field))
        {
            return false;
        }

        var before = _draft.Clone();
        _draft.Remove(table, Key(level), field);
        Remember(before);
        return true;
    }

    public int RevertTable(string table) => RevertWhere(cell => cell.Table == table);

    public int RevertSkill(int skillId) =>
        _byId.TryGetValue(skillId, out var skill) ? RevertWhere(cell => cell.Table == skill.EsaiiTable || cell.Table == skill.EsaTable || OwnCell(cell, skillId)) : 0;

    public SkillFormula? FormulaOf(int skillId, int level) =>
        _draft.TryGet(SkillFormulaSet.Table, Key(skillId), SkillFormulaSet.Field(level), out var text) ? SkillFormulaJson.Read(text) : null;

    public IReadOnlyList<int> FormulaLevels(int skillId) =>
        [.. _draft.Cells.Where(cell => cell.Table == SkillFormulaSet.Table && cell.Row == Key(skillId) && SkillFormulaSet.TryLevel(cell.Field, out _)).Select(cell => int.Parse(cell.Field[SkillFormulaSet.LevelPrefix.Length..], CultureInfo.InvariantCulture)).Order()];

    public int TopLevelOf(int skillId) =>
        _byId.TryGetValue(skillId, out var skill) ? Math.Clamp(skill.MaxSkillLevel, FirstLevel, LastLevel) : FirstLevel;

    public IReadOnlyList<FormulaIssue> SetFormula(int skillId, IEnumerable<int> levels, SkillFormula formula)
    {
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentNullException.ThrowIfNull(formula);
        var issues = SkillFormulaJson.Check(formula);
        if (issues.Count > 0 || !_byId.ContainsKey(skillId))
        {
            return issues;
        }

        var wanted = levels.Where(level => level is >= FirstLevel and <= LastLevel).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return issues;
        }

        var before = _draft.Clone();
        var text = SkillFormulaJson.Write(formula);
        foreach (var level in wanted)
        {
            _draft.Set(SkillFormulaSet.Table, Key(skillId), SkillFormulaSet.Field(level), text);
        }

        Remember(before);
        return issues;
    }

    public int ClearFormula(int skillId, IEnumerable<int> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        var wanted = levels.ToHashSet();
        var cells = _draft.Cells
            .Where(cell => cell.Table == SkillFormulaSet.Table && cell.Row == Key(skillId) && SkillFormulaSet.TryLevel(cell.Field, out var level) && wanted.Contains(level))
            .ToList();
        if (cells.Count == 0)
        {
            return 0;
        }

        var before = _draft.Clone();
        foreach (var cell in cells)
        {
            _draft.Remove(cell.Table, cell.Row, cell.Field);
        }

        Remember(before);
        return cells.Count;
    }

    public SkillTableRow? ActionRow(int skillId, int level, bool original = false)
    {
        if (!_byId.TryGetValue(skillId, out var skill) || !_rows.TryGetValue(skill.EsaTable, out var rows))
        {
            return null;
        }

        var at = rows.Keys.Where(known => known <= level).DefaultIfEmpty(-1).Max();
        if (at < 0)
        {
            return null;
        }

        var columns = new Dictionary<string, string>(rows[at], StringComparer.Ordinal);
        if (!original)
        {
            foreach (var field in columns.Keys.ToList())
            {
                columns[field] = Value(skill.EsaTable, at, field);
            }
        }

        return new SkillTableRow { Table = skill.EsaTable, Level = level, Columns = columns };
    }

    public IReadOnlyList<string> NumericColumns(int skillId) =>
        _byId.TryGetValue(skillId, out var skill) && Table(skill.EsaTable) is { } view
            ? [.. view.Columns.Where(column => !column.IsKey && (column.IsInteger || column.IsFloat)).Select(column => column.Name)]
            : [];

    public bool HasMaster(int skillId) => _masters.ContainsKey(skillId);

    public SkillMasterView? MasterOf(int skillId)
    {
        if (!_masters.TryGetValue(skillId, out var original))
        {
            return null;
        }

        var itemId = MasterCell(skillId, SkillMasterNames.ItemField, original.ItemId);
        var count = MasterCell(skillId, SkillMasterNames.CountField, original.ItemCount);
        return new SkillMasterView(skillId, itemId, count, original.ItemId, original.ItemCount, itemId != original.ItemId || count != original.ItemCount);
    }

    public IReadOnlyList<CellIssue> SetMaster(int skillId, int itemId, int count)
    {
        if (!_masters.TryGetValue(skillId, out var original))
        {
            return [new CellIssue(CellIssueCode.NoSuchCell, true, SkillMasterNames.Table + "/" + Key(skillId))];
        }

        var issues = new List<CellIssue>();
        if (itemId <= 0)
        {
            issues.Add(new CellIssue(CellIssueCode.Negative, true, itemId.ToString(CultureInfo.InvariantCulture)));
        }

        if (count < 1 || count > SkillMasterNames.CountLimit)
        {
            issues.Add(new CellIssue(CellIssueCode.OutOfRange, true, count.ToString(CultureInfo.InvariantCulture)));
        }

        if (issues.Count > 0)
        {
            return issues;
        }

        var before = _draft.Clone();
        WriteMaster(skillId, SkillMasterNames.ItemField, itemId, original.ItemId);
        WriteMaster(skillId, SkillMasterNames.CountField, count, original.ItemCount);
        Remember(before);
        return issues;
    }

    public bool RevertMaster(int skillId)
    {
        var cells = _draft.Cells.Where(cell => cell.Table == SkillMasterNames.Table && cell.Row == Key(skillId)).ToList();
        if (cells.Count == 0)
        {
            return false;
        }

        var before = _draft.Clone();
        foreach (var cell in cells)
        {
            _draft.Remove(cell.Table, cell.Row, cell.Field);
        }

        Remember(before);
        return true;
    }

    public int RevertAll() => RevertWhere(_ => true);

    public IReadOnlyList<SkillDiffEntry> Diff(int? skillId = null)
    {
        var filter = skillId is { } id && _byId.TryGetValue(id, out var skill) ? new HashSet<string>([skill.EsaiiTable, skill.EsaTable], StringComparer.Ordinal) : null;
        var entries = new List<SkillDiffEntry>();
        foreach (var cell in _draft.Cells)
        {
            if (cell.Table == SkillFormulaSet.Table || cell.Table == SkillMasterNames.Table || MapMusicNames.Owns(cell.Table))
            {
                continue;
            }

            if (filter is not null && !filter.Contains(cell.Table) && !(cell.Table == SkillTable && cell.Row == Key(skillId!.Value)) || !int.TryParse(cell.Row, NumberStyles.Integer, CultureInfo.InvariantCulture, out var level))
            {
                continue;
            }

            var table = Table(cell.Table);
            entries.Add(new SkillDiffEntry(cell.Table, level, cell.Field, Original(cell.Table, level, cell.Field), cell.Value, table?.UserCount ?? 0));
        }

        return entries;
    }

    public void ReplacePack(OverridePack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        _draft = pack.Clone();
        _undo.Clear();
        _redo.Clear();
    }

    private static string Key(int level) => level.ToString(CultureInfo.InvariantCulture);

    private static bool OwnCell(OverrideCell cell, int skillId) =>
        (cell.Table == SkillFormulaSet.Table || cell.Table == SkillMasterNames.Table || cell.Table == SkillTable) && cell.Row == Key(skillId);

    private int MasterCell(int skillId, string field, int original) =>
        _draft.TryGet(SkillMasterNames.Table, Key(skillId), field, out var text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : original;

    private void WriteMaster(int skillId, string field, int value, int original)
    {
        if (value == original)
        {
            _draft.Remove(SkillMasterNames.Table, Key(skillId), field);
            return;
        }

        _draft.SetOriginal(SkillMasterNames.Table, Key(skillId), field, original.ToString(CultureInfo.InvariantCulture));
        _draft.Set(SkillMasterNames.Table, Key(skillId), field, value.ToString(CultureInfo.InvariantCulture));
    }

    private void LoadJobs()
    {
        var aliases = SkillJobs.Aliases(_baseline.LoadRawRows("JobTypeInfo")
            .Select(row => (Raw: row.GetValueOrDefault("Name") ?? string.Empty, Translated: _names.Apply("JobTypeInfo", int.TryParse(row.GetValueOrDefault("JobType"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0, "Name", row.GetValueOrDefault("Name") ?? string.Empty))));
        var cards = _baseline.LoadSkillCards().GroupBy(card => card.Id).ToDictionary(group => group.Key, group => group.First());
        foreach (var skill in _skills)
        {
            if (skill.SkillCardId > 0 && cards.TryGetValue(skill.SkillCardId, out var card))
            {
                var jobs = SkillJobs.Parse(card.Job, aliases);
                if (jobs.Count > 0)
                {
                    _jobs[skill.Id] = jobs;
                    foreach (var job in jobs.Where(job => job != SkillJobs.AllJobs))
                    {
                        _jobNames.Add(job);
                    }
                }
            }
        }
    }

    private static CellSetResult Rejected(CellIssueCode code, string detail) => new(false, string.Empty, [new CellIssue(code, true, detail)]);

    private static bool Matches(SkillParam2Entry skill, string name, string term) =>
        name.Contains(term, StringComparison.OrdinalIgnoreCase)
        || skill.Id.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.Ordinal)
        || skill.EsaiiTable.Contains(term, StringComparison.OrdinalIgnoreCase)
        || skill.EsaTable.Contains(term, StringComparison.OrdinalIgnoreCase);

    private void Load(IReadOnlyList<SkillTableRow> rows)
    {
        foreach (var row in rows)
        {
            if (!_rows.TryGetValue(row.Table, out var levels))
            {
                levels = [];
                _rows[row.Table] = levels;
            }

            levels[row.Level] = row.Columns;
        }
    }

    private void Observe(SkillTableKind kind, IReadOnlyList<SkillTableRow> rows)
    {
        foreach (var row in rows)
        {
            foreach (var (column, text) in row.Columns)
            {
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                {
                    continue;
                }

                var key = (kind, column);
                _observed[key] = _observed.TryGetValue(key, out var seen) ? (Math.Min(seen.Min, value), Math.Max(seen.Max, value)) : (value, value);
            }
        }
    }

    private CellSetResult Evaluate(string table, int level, string field, string text)
    {
        var view = Table(table);
        var column = view?.Column(field);
        if (view is null || column is null || !view.Rows.TryGetValue(level, out var row) || !row.ContainsKey(field))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.NoSuchCell, true, table + "/" + Key(level) + "/" + field)]);
        }

        return CellValidator.Evaluate(column, text, _observed.TryGetValue((view.Kind, field), out var seen) ? new CellRange(seen.Min, seen.Max) : null);
    }

    private List<(int Level, string Value)> Plan(string table, string field, IEnumerable<int>? levels, Func<int, double, double> compute)
    {
        var plan = new List<(int Level, string Value)>();
        var view = Table(table);
        var column = view?.Column(field);
        if (view is null || column is null || !column.Editable)
        {
            return plan;
        }

        var wanted = levels is null ? view.Rows.Keys.ToList() : levels.Where(view.Rows.ContainsKey).ToList();
        foreach (var level in wanted)
        {
            if (!double.TryParse(Value(table, level, field), NumberStyles.Float, CultureInfo.InvariantCulture, out var current))
            {
                continue;
            }

            plan.Add((level, CellValidator.Format(column, compute(level, current))));
        }

        return plan;
    }

    private CellSetResult Commit(string table, string field, List<(int Level, string Value)> plan)
    {
        if (plan.Count == 0)
        {
            return Rejected(CellIssueCode.NotEditable, field);
        }

        var issues = new List<CellIssue>();
        foreach (var (level, value) in plan)
        {
            var result = Evaluate(table, level, field, value);
            if (result.Errors.Count > 0)
            {
                return result;
            }

            issues.AddRange(result.Issues.Where(issue => !issues.Any(known => known.Code == issue.Code && known.Detail == issue.Detail)));
        }

        var before = _draft.Clone();
        foreach (var (level, value) in plan)
        {
            Write(table, level, field, value);
        }

        Remember(before);
        return new CellSetResult(true, plan[0].Value, issues);
    }

    private void Write(string table, int level, string field, string value)
    {
        if (string.Equals(value, Original(table, level, field), StringComparison.Ordinal) || CellValidator.SameNumber(value, Original(table, level, field)))
        {
            _draft.Remove(table, Key(level), field);
        }
        else
        {
            _draft.SetOriginal(table, Key(level), field, Original(table, level, field));
            _draft.Set(table, Key(level), field, value);
        }
    }

    private int RevertWhere(Func<OverrideCell, bool> match)
    {
        var cells = _draft.Cells.Where(match).ToList();
        if (cells.Count == 0)
        {
            return 0;
        }

        var before = _draft.Clone();
        foreach (var cell in cells)
        {
            _draft.Remove(cell.Table, cell.Row, cell.Field);
        }

        Remember(before);
        return cells.Count;
    }

    private void Remember(OverridePack before)
    {
        _undo.Add(before);
        if (_undo.Count > UndoDepth)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
    }
}
