using System.Globalization;
using tPoseidon.Core.Common;

namespace tPoseidon.Core.LibConfig;

public sealed record MonsterListItem(int Id, string Name, int Level, int Type, bool IsBoss, long MaxHp, int Exp, int DropIndex, bool HasChanges, bool IsClone, bool FromFile, string SpriteFile)
{
    public bool IsExternal { get; init; }
}

public sealed record MonsterDiffEntry(string Table, int Id, string Field, string Original, string Changed);

public sealed record MonsterFilter
{
    public string? Query { get; init; }

    public int? Type { get; init; }

    public int? MinLevel { get; init; }

    public int? MaxLevel { get; init; }

    public bool BossOnly { get; init; }

    public bool ChangedOnly { get; init; }
}

public sealed record MonsterCloneResult(bool Done, int Id, CellIssueCode? Problem);

public enum MonsterBulkMode
{
    Percent,
    Add,
    Set,
}

public sealed record MonsterBulkResult(int Changed, int Skipped, IReadOnlyList<CellIssue> Issues);

public sealed class MonsterEditorSession
{
    private const int UndoDepth = 200;

    private readonly TranslationOverrides _names;

    private readonly Dictionary<string, List<CellColumn>> _columns = new(StringComparer.Ordinal);

    private readonly Dictionary<string, SortedDictionary<int, IReadOnlyDictionary<string, string>>> _rows = new(StringComparer.Ordinal);

    private readonly Dictionary<string, ColumnObservation> _observed = new(StringComparer.Ordinal);

    private readonly List<(long From, long To)> _reserved;

    private readonly HashSet<int> _external = [];

    private readonly MonsterOverrides _file;

    private readonly List<OverridePack> _undo = [];

    private readonly List<OverridePack> _redo = [];

    private OverridePack _draft;

    public MonsterEditorSession(LibConfigXmlReader baseline, OverridePack? pack = null, IEnumerable<(long From, long To)>? reserved = null, LibConfigXmlReader? extended = null, MonsterOverrides? fileOverrides = null)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        var raw = (extended ?? baseline).WithItemOverrides(PackOverrides.None);
        var plain = extended is null ? null : baseline.WithItemOverrides(PackOverrides.None);
        _names = baseline.Overrides;
        _file = fileOverrides ?? MonsterOverrides.Default();
        _draft = pack?.Clone() ?? new OverridePack();
        _reserved = [.. reserved ?? []];
        var numbers = new Dictionary<string, (double Min, double Max)>(StringComparer.Ordinal);
        var lengths = new Dictionary<string, int>(StringComparer.Ordinal);
        var values = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var table in MonsterNames.EditableTables)
        {
            var columns = raw.LoadTableFields(table).Select(field => new CellColumn(field.Name, field.DataType, field.IsKey)).ToList();
            if (columns.Count == 0)
            {
                continue;
            }

            var serverSide = table == MonsterNames.Table;
            if (serverSide)
            {
                columns.Add(new CellColumn(MonsterNames.HitsField, "INT", false));
            }

            _columns[table] = columns;
            var rows = new SortedDictionary<int, IReadOnlyDictionary<string, string>>();
            foreach (var loaded in raw.LoadRawRows(table))
            {
                IReadOnlyDictionary<string, string> row = serverSide ? new Dictionary<string, string>(loaded, StringComparer.Ordinal) { [MonsterNames.HitsField] = "1" } : loaded;
                if (row.TryGetValue(MonsterNames.KeyField, out var key) && int.TryParse(key.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                {
                    rows[id] = row;
                }

                foreach (var column in columns.Where(column => !column.IsKey))
                {
                    if (!row.TryGetValue(column.Name, out var text))
                    {
                        continue;
                    }

                    var name = Observe(table, column.Name);
                    if (column.Editable && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                    {
                        numbers[name] = numbers.TryGetValue(name, out var seen) ? (Math.Min(seen.Min, number), Math.Max(seen.Max, number)) : (number, number);
                    }
                    else if (column.IsText)
                    {
                        lengths[name] = Math.Max(lengths.GetValueOrDefault(name), text.Length);
                    }
                    else if (column.IsEnum)
                    {
                        if (!values.TryGetValue(name, out var set))
                        {
                            set = new HashSet<string>(StringComparer.Ordinal);
                            values[name] = set;
                        }

                        set.Add(text.Trim());
                    }
                }
            }

            _rows[table] = rows;
            if (plain is not null && table == MonsterNames.Table)
            {
                var own = new HashSet<int>();
                foreach (var row in plain.LoadRawRows(table))
                {
                    if (row.TryGetValue(MonsterNames.KeyField, out var key) && int.TryParse(key.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                    {
                        own.Add(id);
                    }
                }

                foreach (var id in rows.Keys.Where(id => !own.Contains(id)))
                {
                    _external.Add(id);
                }
            }
        }

        foreach (var table in _columns.Keys)
        {
            foreach (var column in _columns[table])
            {
                var name = Observe(table, column.Name);
                if (table == MonsterNames.Table && column.Name == MonsterNames.HitsField)
                {
                    _observed[name] = new ColumnObservation(new CellRange(1, MonsterNames.MaxHits), 0, new HashSet<string>());
                    continue;
                }

                _observed[name] = new ColumnObservation(
                    numbers.TryGetValue(name, out var range) ? new CellRange(range.Min, range.Max) : null,
                    lengths.GetValueOrDefault(name),
                    values.TryGetValue(name, out var enums) ? enums : new HashSet<string>());
            }
        }
    }

    public OverridePack Pack => _draft;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public int ChangeCount => _draft.Cells.Count(cell => IsOurs(cell.Table)) + _draft.AddedRows.Count(row => IsOurs(row.Table));

    public int Count => (_rows.TryGetValue(MonsterNames.Table, out var rows) ? rows.Count : 0) + _draft.AddedIn(MonsterNames.Table).Count;

    public int ExternalCount => _external.Count;

    public int FileCount => _file.ById.Count;

    public IReadOnlyList<int> Types => [.. All().Select(item => item.Type).Distinct().Order()];

    public IReadOnlyList<CellColumn> Columns(string table) => _columns.TryGetValue(table, out var list) ? list : [];

    public CellColumn? Column(string table, string field) => Columns(table).FirstOrDefault(column => string.Equals(column.Name, field, StringComparison.Ordinal));

    public bool HasLook(int id) => Source(MonsterNames.LookTable, id) is not null;

    public bool Exists(int id) => Source(MonsterNames.Table, id) is not null;

    public bool IsClone(int id) => _draft.IsAdded(MonsterNames.Table, Key(id));

    public bool IsExternal(int id) => _external.Contains(id);

    public IReadOnlyList<MonsterListItem> Search(MonsterFilter? filter = null)
    {
        filter ??= new MonsterFilter();
        var terms = (filter.Query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var found = new List<MonsterListItem>();
        foreach (var item in All())
        {
            if (filter.Type is { } type && item.Type != type
                || filter.MinLevel is { } low && item.Level < low
                || filter.MaxLevel is { } high && item.Level > high
                || filter.BossOnly && !item.IsBoss
                || filter.ChangedOnly && !item.HasChanges
                || !terms.All(term => item.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || item.Id.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.Ordinal)))
            {
                continue;
            }

            found.Add(item);
        }

        return found;
    }

    public MonsterListItem? Find(int id) => Describe(id);

    public string Original(string table, int id, string field) =>
        Source(table, id) is { } row && row.TryGetValue(field, out var value) ? (field == MonsterNames.KeyField ? Key(id) : value) : string.Empty;

    public string? FileValue(string table, int id, string field) =>
        table == MonsterNames.Table && _file.Get(id) is { } entry ? MonsterOverrides.ValueOf(entry, field) : null;

    public bool IsFromFile(string table, int id, string field) => FileValue(table, id, field) is not null && !_draft.Has(table, Key(id), field);

    public string Value(string table, int id, string field)
    {
        if (_draft.TryGet(table, Key(id), field, out var changed))
        {
            return changed;
        }

        return FileValue(table, id, field) ?? Original(table, id, field);
    }

    public string Name(int id)
    {
        if (_draft.TryGet(MonsterNames.Table, Key(id), MonsterNames.NameField, out var changed))
        {
            return changed;
        }

        if (FileValue(MonsterNames.Table, id, MonsterNames.NameField) is { } fromFile)
        {
            return fromFile;
        }

        return _names.Apply(MonsterNames.Table, id, MonsterNames.NameField, Original(MonsterNames.Table, id, MonsterNames.NameField)).Trim();
    }

    public bool IsChanged(string table, int id, string field) => _draft.Has(table, Key(id), field);

    public bool HasChanges(int id) => IsClone(id) || _draft.TryGetRow(MonsterNames.Table, Key(id), out _) || _draft.TryGetRow(MonsterNames.LookTable, Key(id), out _);

    public IReadOnlyList<CellIssue> Check(string table, int id, string field, string text) => Evaluate(table, id, field, text).Issues;

    public CellSetResult Set(string table, int id, string field, string text)
    {
        var result = Evaluate(table, id, field, text);
        if (result.Errors.Count > 0)
        {
            return result;
        }

        var before = _draft.Clone();
        Write(table, id, field, result.Value);
        Remember(before);
        return result with { Stored = true };
    }

    public MonsterBulkResult Bulk(IEnumerable<int> ids, string field, MonsterBulkMode mode, string amount)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var column = Column(MonsterNames.Table, field);
        var issues = new List<CellIssue>();
        if (column is null || !column.Writable)
        {
            return new MonsterBulkResult(0, 0, [new CellIssue(CellIssueCode.NotEditable, true, field)]);
        }

        if (mode != MonsterBulkMode.Set && !column.Editable)
        {
            return new MonsterBulkResult(0, 0, [new CellIssue(CellIssueCode.NotEditable, true, field)]);
        }

        if (mode != MonsterBulkMode.Set && !CellValidator.TryNumber(amount, out _))
        {
            return new MonsterBulkResult(0, 0, [new CellIssue(CellIssueCode.NotANumber, true, amount)]);
        }

        var before = _draft.Clone();
        var changed = 0;
        var skipped = 0;
        foreach (var id in ids.Distinct())
        {
            if (IsExternal(id) || Source(MonsterNames.Table, id) is null)
            {
                skipped++;
                continue;
            }

            var text = NextText(id, field, mode, amount);
            var result = Evaluate(MonsterNames.Table, id, field, text);
            if (result.Errors.Count > 0)
            {
                skipped++;
                issues.AddRange(result.Errors);
                continue;
            }

            if (string.Equals(result.Value, Value(MonsterNames.Table, id, field), StringComparison.Ordinal) || CellValidator.SameNumber(result.Value, Value(MonsterNames.Table, id, field)) && !column.IsText)
            {
                continue;
            }

            Write(MonsterNames.Table, id, field, result.Value);
            changed++;
        }

        if (changed > 0)
        {
            Remember(before);
        }

        return new MonsterBulkResult(changed, skipped, issues);
    }

    public CellSetResult CopyLook(int targetId, int sourceId)
    {
        if (IsExternal(targetId))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.ReadOnlyRow, true, MonsterNames.LookTable + "/" + Key(targetId))]);
        }

        if (!HasLook(targetId) || !HasLook(sourceId))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.NoSuchCell, true, MonsterNames.LookTable + "/" + Key(HasLook(targetId) ? sourceId : targetId))]);
        }

        var before = _draft.Clone();
        foreach (var field in MonsterNames.CopiedLookFields.Where(field => Column(MonsterNames.LookTable, field) is not null))
        {
            Write(MonsterNames.LookTable, targetId, field, Value(MonsterNames.LookTable, sourceId, field));
        }

        Remember(before);
        return new CellSetResult(true, Value(MonsterNames.LookTable, targetId, MonsterNames.SpriteField), []);
    }

    public CellSetResult SetLookFile(int targetId, string file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (IsExternal(targetId))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.ReadOnlyRow, true, MonsterNames.LookTable + "/" + Key(targetId))]);
        }

        if (!HasLook(targetId) || Column(MonsterNames.LookTable, MonsterNames.SpriteField) is null || file.Trim().Length == 0)
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.NoSuchCell, true, MonsterNames.LookTable + "/" + Key(targetId))]);
        }

        var before = _draft.Clone();
        Write(MonsterNames.LookTable, targetId, MonsterNames.SpriteField, file.Trim());
        Remember(before);
        return new CellSetResult(true, file.Trim(), []);
    }

    public bool RevertCell(string table, int id, string field)
    {
        if (!_draft.Has(table, Key(id), field))
        {
            return false;
        }

        var before = _draft.Clone();
        _draft.Remove(table, Key(id), field);
        Remember(before);
        return true;
    }

    public int RevertMonster(int id)
    {
        var key = Key(id);
        return RevertWhere(cell => cell.Row == key && IsOurs(cell.Table));
    }

    public int RevertAll() => RevertWhere(cell => IsOurs(cell.Table));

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

    public IReadOnlyList<MonsterDiffEntry> Diff(int? id = null)
    {
        var entries = new List<MonsterDiffEntry>();
        foreach (var cell in _draft.Cells)
        {
            if (!IsOurs(cell.Table) || !int.TryParse(cell.Row, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) || id is { } wanted && number != wanted)
            {
                continue;
            }

            entries.Add(new MonsterDiffEntry(cell.Table, number, cell.Field, Original(cell.Table, number, cell.Field), cell.Value));
        }

        return entries;
    }

    public bool IsFreeId(int id) =>
        id is >= 1 and <= MonsterNames.KeyLimit
        && !MonsterNames.EditableTables.Any(table => _rows.TryGetValue(table, out var rows) && rows.ContainsKey(id))
        && !MonsterNames.EditableTables.Any(table => _draft.IsAdded(table, Key(id)))
        && !_reserved.Any(range => id >= range.From && id <= range.To);

    public int? NextFreeId()
    {
        var highest = MonsterNames.EditableTables.Where(_rows.ContainsKey).SelectMany(table => _rows[table].Keys).Concat(_draft.AddedRows.Where(row => IsOurs(row.Table)).Select(row => int.TryParse(row.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0)).Where(value => value <= MonsterNames.KeyLimit).DefaultIfEmpty(0).Max();
        for (var id = highest + 1; id <= MonsterNames.KeyLimit; id++)
        {
            if (IsFreeId(id))
            {
                return id;
            }
        }

        for (var id = 1; id <= highest; id++)
        {
            if (IsFreeId(id))
            {
                return id;
            }
        }

        return null;
    }

    public MonsterCloneResult Clone(int sourceId, int? newId = null)
    {
        if (Describe(sourceId) is null)
        {
            return new MonsterCloneResult(false, 0, CellIssueCode.NoSuchCell);
        }

        if (IsExternal(sourceId))
        {
            return new MonsterCloneResult(false, 0, CellIssueCode.ReadOnlyRow);
        }

        var id = newId ?? NextFreeId();
        if (id is not { } chosen)
        {
            return new MonsterCloneResult(false, 0, CellIssueCode.OutOfRange);
        }

        if (!IsFreeId(chosen))
        {
            return new MonsterCloneResult(false, chosen, CellIssueCode.OutOfRange);
        }

        var before = _draft.Clone();
        var shown = Name(sourceId);
        foreach (var table in MonsterNames.EditableTables)
        {
            if (Source(table, sourceId) is null)
            {
                continue;
            }

            var like = _draft.TryGetAdded(table, Key(sourceId), out var origin) ? origin : Key(sourceId);
            _draft.AddRow(table, Key(chosen), like);
            if (_draft.TryGetRow(table, Key(sourceId), out var edits))
            {
                foreach (var (field, value) in edits)
                {
                    _draft.SetOriginal(table, Key(chosen), field, Original(table, chosen, field));
                    _draft.Set(table, Key(chosen), field, value);
                }
            }

            if (table == MonsterNames.Table)
            {
                foreach (var field in MonsterOverrides.Fields)
                {
                    if (FileValue(table, sourceId, field) is { } fromFile && !_draft.Has(table, Key(chosen), field))
                    {
                        _draft.SetOriginal(table, Key(chosen), field, Original(table, chosen, field));
                        _draft.Set(table, Key(chosen), field, fromFile);
                    }
                }

                if (!_draft.Has(table, Key(chosen), MonsterNames.NameField) && Column(table, MonsterNames.NameField) is not null)
                {
                    _draft.SetOriginal(table, Key(chosen), MonsterNames.NameField, Original(table, chosen, MonsterNames.NameField));
                    _draft.Set(table, Key(chosen), MonsterNames.NameField, shown);
                }
            }
        }

        Remember(before);
        return new MonsterCloneResult(true, chosen, null);
    }

    public bool DeleteClone(int id)
    {
        if (!IsClone(id))
        {
            return false;
        }

        var before = _draft.Clone();
        foreach (var table in MonsterNames.EditableTables)
        {
            _draft.RemoveRow(table, Key(id));
        }

        Remember(before);
        return true;
    }

    public void ReplacePack(OverridePack pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        _draft = pack.Clone();
        _undo.Clear();
        _redo.Clear();
    }

    private static bool IsOurs(string table) => MonsterNames.EditableTables.Contains(table, StringComparer.Ordinal);

    private static string Observe(string table, string field) => table + "/" + field;

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);

    private IEnumerable<MonsterListItem> All()
    {
        if (!_rows.TryGetValue(MonsterNames.Table, out var rows))
        {
            yield break;
        }

        foreach (var id in rows.Keys)
        {
            yield return Describe(id)!;
        }

        foreach (var added in _draft.AddedIn(MonsterNames.Table))
        {
            if (int.TryParse(added.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && Describe(id) is { } item)
            {
                yield return item;
            }
        }
    }

    private MonsterListItem? Describe(int id)
    {
        if (Source(MonsterNames.Table, id) is null)
        {
            return null;
        }

        var table = MonsterNames.Table;
        return new MonsterListItem(
            id,
            Name(id),
            Number(table, id, MonsterNames.LevelField),
            Number(table, id, MonsterNames.TypeField),
            Number(table, id, MonsterNames.BossField) != 0,
            Long(table, id, MonsterNames.HpField),
            Number(table, id, MonsterNames.ExpField),
            Number(table, id, MonsterNames.DropIndexField),
            HasChanges(id),
            IsClone(id),
            _file.Get(id) is not null,
            Value(MonsterNames.LookTable, id, MonsterNames.SpriteField).Trim()) { IsExternal = IsExternal(id) };
    }

    private int Number(string table, int id, string field) =>
        int.TryParse(Value(table, id, field).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private long Long(string table, int id, string field) =>
        long.TryParse(Value(table, id, field).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private IReadOnlyDictionary<string, string>? Source(string table, int id)
    {
        if (!_rows.TryGetValue(table, out var rows))
        {
            return null;
        }

        if (_draft.TryGetAdded(table, Key(id), out var like))
        {
            return int.TryParse(like, NumberStyles.Integer, CultureInfo.InvariantCulture, out var source) && rows.TryGetValue(source, out var found) ? found : null;
        }

        return rows.GetValueOrDefault(id);
    }

    private string NextText(int id, string field, MonsterBulkMode mode, string amount)
    {
        if (mode == MonsterBulkMode.Set)
        {
            return amount;
        }

        CellValidator.TryNumber(Value(MonsterNames.Table, id, field), out var current);
        CellValidator.TryNumber(amount, out var by);
        var next = mode == MonsterBulkMode.Percent ? current * (1 + by / 100d) : current + by;
        var column = Column(MonsterNames.Table, field)!;
        return CellValidator.Format(column, next);
    }

    private CellSetResult Evaluate(string table, int id, string field, string text)
    {
        var column = Column(table, field);
        if (IsExternal(id))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.ReadOnlyRow, true, table + "/" + Key(id))]);
        }

        if (!IsOurs(table) || column is null || Source(table, id) is not { } row || !row.ContainsKey(field))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.NoSuchCell, true, table + "/" + Key(id) + "/" + field)]);
        }

        return CellValidator.EvaluateField(column, text, _observed.GetValueOrDefault(Observe(table, field)));
    }

    private void Write(string table, int id, string field, string value)
    {
        var original = Original(table, id, field);
        var pinned = FileValue(table, id, field) is not null;
        var same = string.Equals(value, original, StringComparison.Ordinal) || CellValidator.SameNumber(value, original) && Column(table, field)?.IsText != true;
        if (same && !pinned)
        {
            _draft.Remove(table, Key(id), field);
        }
        else
        {
            _draft.SetOriginal(table, Key(id), field, original);
            _draft.Set(table, Key(id), field, value);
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
