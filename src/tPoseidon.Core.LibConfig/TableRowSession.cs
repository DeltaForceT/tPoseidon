using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public readonly record struct RowRef(string Table, int Id);

public sealed record RowKind(
    string Table,
    string Family,
    string KeyField,
    string? NameField,
    IReadOnlyList<string> ItemFields,
    bool KeyIsItem,
    bool CanClone,
    int KeyMin,
    int KeyMax);

public sealed record RowLimit(double Min, double Max);

public sealed record RowTableData(RowKind Kind, IReadOnlyList<CellColumn> Columns, IReadOnlyList<IReadOnlyDictionary<string, string>> Rows, IReadOnlySet<int> External);

public sealed record RowListItem(string Table, int Id, string Name, string Family, IReadOnlyList<int> Items, bool HasChanges, bool IsClone, bool IsExternal)
{
    public RowRef Ref => new(Table, Id);
}

public sealed record RowFilter
{
    public string? Query { get; init; }

    public string? Family { get; init; }

    public string? Table { get; init; }

    public int? ItemId { get; init; }

    public int? MinId { get; init; }

    public int? MaxId { get; init; }

    public bool ChangedOnly { get; init; }
}

public sealed record RowDiffEntry(string Table, int Id, string Field, string Original, string Changed);

public sealed record RowCloneResult(bool Done, RowRef Ref, CellIssueCode? Problem);

public sealed record RowUse(RowListItem Row, string Field);

public sealed class TableRowSession
{
    private const int UndoDepth = 200;

    private readonly TranslationOverrides _names;

    private readonly Dictionary<string, RowKind> _kinds = new(StringComparer.Ordinal);

    private readonly List<string> _order = [];

    private readonly Dictionary<string, List<CellColumn>> _columns = new(StringComparer.Ordinal);

    private readonly Dictionary<string, SortedDictionary<int, IReadOnlyDictionary<string, string>>> _rows = new(StringComparer.Ordinal);

    private readonly Dictionary<string, ColumnObservation> _observed = new(StringComparer.Ordinal);

    private readonly HashSet<RowRef> _external = [];

    private readonly Func<RowKind, string, RowLimit?> _limits;

    private readonly List<OverridePack> _undo = [];

    private readonly List<OverridePack> _redo = [];

    private OverridePack _draft;

    public TableRowSession(IEnumerable<RowTableData> data, TranslationOverrides? names, OverridePack? pack = null, Func<RowKind, string, RowLimit?>? limits = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        _names = names ?? TranslationOverrides.None;
        _draft = pack?.Clone() ?? new OverridePack();
        _limits = limits ?? ((_, _) => null);
        var numbers = new Dictionary<string, (double Min, double Max)>(StringComparer.Ordinal);
        var lengths = new Dictionary<string, int>(StringComparer.Ordinal);
        var values = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var table in data)
        {
            var kind = table.Kind;
            if (table.Columns.Count == 0)
            {
                continue;
            }

            _kinds[kind.Table] = kind;
            _order.Add(kind.Table);
            _columns[kind.Table] = [.. table.Columns];
            var rows = new SortedDictionary<int, IReadOnlyDictionary<string, string>>();
            foreach (var row in table.Rows)
            {
                if (row.TryGetValue(kind.KeyField, out var key) && int.TryParse(key.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                {
                    rows[id] = row;
                }

                foreach (var column in table.Columns.Where(column => !column.IsKey))
                {
                    if (!row.TryGetValue(column.Name, out var text))
                    {
                        continue;
                    }

                    var name = Observe(kind.Table, column.Name);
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

            _rows[kind.Table] = rows;
            foreach (var id in table.External)
            {
                _external.Add(new RowRef(kind.Table, id));
            }

            foreach (var column in table.Columns)
            {
                var name = Observe(kind.Table, column.Name);
                _observed[name] = new ColumnObservation(
                    numbers.TryGetValue(name, out var range) ? new CellRange(range.Min, range.Max) : null,
                    lengths.GetValueOrDefault(name),
                    values.TryGetValue(name, out var enums) ? enums : new HashSet<string>());
            }
        }
    }

    public Func<int, string>? ItemName { get; set; }

    public Func<int, bool>? ItemExists { get; set; }

    public Func<TableRowSession, RowRef, string, double, IEnumerable<CellIssue>>? Rules { get; set; }

    public OverridePack Pack => _draft;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public int ChangeCount => _draft.Cells.Count(cell => IsOurs(cell.Table)) + _draft.AddedRows.Count(row => IsOurs(row.Table));

    public int Count => _rows.Sum(pair => pair.Value.Count) + _draft.AddedRows.Count(row => IsOurs(row.Table));

    public int ExternalCount => _external.Count;

    public IReadOnlyList<RowKind> Kinds => [.. _order.Select(table => _kinds[table])];

    public IReadOnlyList<string> Families => [.. Kinds.Select(kind => kind.Family).Distinct(StringComparer.Ordinal)];

    public bool OwnsTable(string table) => IsOurs(table);

    public RowKind? KindOf(string table) => _kinds.GetValueOrDefault(table);

    public IReadOnlyList<CellColumn> Columns(string table) => _columns.TryGetValue(table, out var list) ? list : [];

    public CellColumn? Column(string table, string field) => Columns(table).FirstOrDefault(column => string.Equals(column.Name, field, StringComparison.Ordinal));

    public bool Exists(RowRef row) => Source(row) is not null;

    public bool IsClone(RowRef row) => _draft.IsAdded(row.Table, Key(row.Id));

    public bool IsExternal(RowRef row) => _external.Contains(row);

    public IReadOnlyList<int> Ids(string table) => _rows.TryGetValue(table, out var rows) ? [.. rows.Keys.Concat(_draft.AddedIn(table).Select(added => int.TryParse(added.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0).Where(id => id != 0))] : [];

    public IReadOnlyList<RowListItem> Search(RowFilter? filter = null)
    {
        filter ??= new RowFilter();
        var terms = (filter.Query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var found = new List<RowListItem>();
        foreach (var item in All())
        {
            if (filter.Family is { } family && !string.Equals(item.Family, family, StringComparison.Ordinal)
                || filter.Table is { } table && !string.Equals(item.Table, table, StringComparison.Ordinal)
                || filter.MinId is { } low && item.Id < low
                || filter.MaxId is { } high && item.Id > high
                || filter.ChangedOnly && !item.HasChanges
                || filter.ItemId is { } wanted && !item.Items.Contains(wanted)
                || !terms.All(term => Matches(item, term)))
            {
                continue;
            }

            found.Add(item);
        }

        return found;
    }

    public RowListItem? Find(RowRef row) => Describe(row);

    public IReadOnlyList<RowListItem> RowsOfKey(int id)
    {
        var found = new List<RowListItem>();
        foreach (var table in _order)
        {
            if (Describe(new RowRef(table, id)) is { } item)
            {
                found.Add(item);
            }
        }

        return found;
    }

    public IReadOnlyList<RowUse> Using(int itemId)
    {
        var uses = new List<RowUse>();
        if (itemId <= 0)
        {
            return uses;
        }

        foreach (var item in All())
        {
            var kind = _kinds[item.Table];
            if (kind.KeyIsItem && item.Id == itemId)
            {
                uses.Add(new RowUse(item, kind.KeyField));
            }

            foreach (var field in kind.ItemFields.Where(field => Number(item.Table, item.Id, field) == itemId))
            {
                uses.Add(new RowUse(item, field));
            }
        }

        return uses;
    }

    public string Original(string table, int id, string field)
    {
        return Source(new RowRef(table, id)) is { } row && row.TryGetValue(field, out var value) ? (_kinds.TryGetValue(table, out var kind) && field == kind.KeyField ? Key(id) : value) : string.Empty;
    }

    public string Value(string table, int id, string field) =>
        _draft.TryGet(table, Key(id), field, out var changed) ? changed : Original(table, id, field);

    public string Name(RowRef row)
    {
        if (!_kinds.TryGetValue(row.Table, out var kind) || kind.NameField is not { } field)
        {
            return string.Empty;
        }

        if (_draft.TryGet(row.Table, Key(row.Id), field, out var changed))
        {
            return changed.Trim();
        }

        return _names.Apply(row.Table, row.Id, field, Original(row.Table, row.Id, field)).Trim();
    }

    public bool IsChanged(string table, int id, string field) => _draft.Has(table, Key(id), field);

    public bool HasChanges(RowRef row) => IsClone(row) || _draft.TryGetRow(row.Table, Key(row.Id), out _);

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

    public BulkResult Bulk(IEnumerable<RowRef> rows, string field, BulkMode mode, string amount)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var issues = new List<CellIssue>();
        if (mode != BulkMode.Set && !CellValidator.TryNumber(amount, out _) || mode == BulkMode.Set && string.IsNullOrWhiteSpace(amount))
        {
            return new BulkResult(0, 0, [new CellIssue(CellIssueCode.NotANumber, true, amount ?? string.Empty)]);
        }

        var before = _draft.Clone();
        var changed = 0;
        var skipped = 0;
        foreach (var row in rows.Distinct())
        {
            var column = Column(row.Table, field);
            if (IsExternal(row) || Source(row) is null || column is null || !column.Writable || mode != BulkMode.Set && !column.Editable)
            {
                skipped++;
                continue;
            }

            var text = NextText(row, column, mode, amount ?? string.Empty);
            var result = Evaluate(row.Table, row.Id, field, text);
            if (result.Errors.Count > 0)
            {
                issues.AddRange(result.Errors);
                skipped++;
                continue;
            }

            var current = Value(row.Table, row.Id, field);
            if (string.Equals(result.Value, current, StringComparison.Ordinal) || CellValidator.SameNumber(result.Value, current) && !column.IsText)
            {
                skipped++;
                continue;
            }

            Write(row.Table, row.Id, field, result.Value);
            changed++;
        }

        if (changed > 0)
        {
            Remember(before);
        }

        return new BulkResult(changed, skipped, issues);
    }

    public IReadOnlyList<string> BulkFields(IEnumerable<RowRef> rows) =>
        [.. rows.Select(row => row.Table).Distinct(StringComparer.Ordinal).SelectMany(table => Columns(table).Where(column => column.Editable && !column.IsKey && !(_kinds[table].ItemFields.Contains(column.Name, StringComparer.Ordinal))).Select(column => column.Name)).Distinct(StringComparer.Ordinal)];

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

    public int RevertRow(RowRef row)
    {
        var key = Key(row.Id);
        return RevertWhere(cell => cell.Row == key && string.Equals(cell.Table, row.Table, StringComparison.Ordinal));
    }

    public int RevertRows(IEnumerable<RowRef> rows)
    {
        var wanted = rows.Select(row => (row.Table, Key(row.Id))).ToHashSet();
        return RevertWhere(cell => wanted.Contains((cell.Table, cell.Row)));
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

    public IReadOnlyList<RowDiffEntry> Diff(RowRef? row = null)
    {
        var entries = new List<RowDiffEntry>();
        foreach (var cell in _draft.Cells)
        {
            if (!IsOurs(cell.Table) || !int.TryParse(cell.Row, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) || row is { } wanted && (number != wanted.Id || !string.Equals(cell.Table, wanted.Table, StringComparison.Ordinal)))
            {
                continue;
            }

            entries.Add(new RowDiffEntry(cell.Table, number, cell.Field, Original(cell.Table, number, cell.Field), cell.Value));
        }

        return entries;
    }

    public bool IsFreeId(string table, int id) =>
        _kinds.TryGetValue(table, out var kind) && kind.CanClone && id >= Math.Max(kind.KeyMin, 1) && id <= kind.KeyMax && _rows.TryGetValue(table, out var rows) && !rows.ContainsKey(id) && !_draft.IsAdded(table, Key(id));

    public int? NextFreeId(string table)
    {
        if (!_kinds.TryGetValue(table, out var kind) || kind.KeyIsItem || !_rows.TryGetValue(table, out var rows))
        {
            return null;
        }

        var highest = rows.Keys.Concat(_draft.AddedIn(table).Select(row => int.TryParse(row.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0)).DefaultIfEmpty(0).Max();
        for (var id = Math.Max(highest + 1, Math.Max(kind.KeyMin, 1)); id <= kind.KeyMax; id++)
        {
            if (IsFreeId(table, id))
            {
                return id;
            }
        }

        return null;
    }

    public RowCloneResult Clone(RowRef source, int? newId = null)
    {
        if (Describe(source) is null || !_kinds.TryGetValue(source.Table, out var kind))
        {
            return new RowCloneResult(false, default, CellIssueCode.NoSuchCell);
        }

        if (IsExternal(source))
        {
            return new RowCloneResult(false, default, CellIssueCode.ReadOnlyRow);
        }

        var id = newId ?? NextFreeId(source.Table);
        if (id is not { } chosen)
        {
            return new RowCloneResult(false, default, CellIssueCode.OutOfRange);
        }

        var created = new RowRef(source.Table, chosen);
        if (!IsFreeId(source.Table, chosen))
        {
            return new RowCloneResult(false, created, CellIssueCode.OutOfRange);
        }

        if (kind.KeyIsItem && ItemExists is { } exists && !exists(chosen))
        {
            return new RowCloneResult(false, created, CellIssueCode.UnknownItem);
        }

        var before = _draft.Clone();
        var shown = Name(source);
        var like = _draft.TryGetAdded(source.Table, Key(source.Id), out var origin) ? origin : Key(source.Id);
        _draft.AddRow(source.Table, Key(chosen), like);
        if (_draft.TryGetRow(source.Table, Key(source.Id), out var edits))
        {
            foreach (var (field, value) in edits)
            {
                _draft.SetOriginal(source.Table, Key(chosen), field, Original(source.Table, chosen, field));
                _draft.Set(source.Table, Key(chosen), field, value);
            }
        }

        if (kind.NameField is { } nameField && !_draft.Has(source.Table, Key(chosen), nameField) && Column(source.Table, nameField) is not null)
        {
            _draft.SetOriginal(source.Table, Key(chosen), nameField, Original(source.Table, chosen, nameField));
            _draft.Set(source.Table, Key(chosen), nameField, shown);
        }

        Remember(before);
        return new RowCloneResult(true, created, null);
    }

    public bool DeleteClone(RowRef row)
    {
        if (!IsClone(row))
        {
            return false;
        }

        var before = _draft.Clone();
        _draft.RemoveRow(row.Table, Key(row.Id));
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

    private bool IsOurs(string table) => _kinds.ContainsKey(table);

    private static string Observe(string table, string field) => table + "/" + field;

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);

    private bool Matches(RowListItem item, string term)
    {
        if (item.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || item.Id.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.Ordinal))
        {
            return true;
        }

        return ItemName is not null && item.Items.Any(id => ItemName(id).Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    private IEnumerable<RowListItem> All()
    {
        foreach (var table in _order)
        {
            if (!_rows.TryGetValue(table, out var rows))
            {
                continue;
            }

            foreach (var id in rows.Keys)
            {
                yield return Describe(new RowRef(table, id))!;
            }

            foreach (var added in _draft.AddedIn(table))
            {
                if (int.TryParse(added.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && Describe(new RowRef(table, id)) is { } item)
                {
                    yield return item;
                }
            }
        }
    }

    private RowListItem? Describe(RowRef row)
    {
        if (Source(row) is null || !_kinds.TryGetValue(row.Table, out var kind))
        {
            return null;
        }

        var items = new List<int>();
        if (kind.KeyIsItem)
        {
            items.Add(row.Id);
        }

        foreach (var field in kind.ItemFields)
        {
            if (Number(row.Table, row.Id, field) is var id and > 0 && !items.Contains(id))
            {
                items.Add(id);
            }
        }

        return new RowListItem(row.Table, row.Id, Name(row), kind.Family, items, HasChanges(row), IsClone(row), IsExternal(row));
    }

    private int Number(string table, int id, string field) =>
        int.TryParse(Value(table, id, field).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private IReadOnlyDictionary<string, string>? Source(RowRef row)
    {
        if (!_rows.TryGetValue(row.Table, out var rows))
        {
            return null;
        }

        if (_draft.TryGetAdded(row.Table, Key(row.Id), out var like))
        {
            return int.TryParse(like, NumberStyles.Integer, CultureInfo.InvariantCulture, out var source) && rows.TryGetValue(source, out var found) ? found : null;
        }

        return rows.GetValueOrDefault(row.Id);
    }

    private string NextText(RowRef row, CellColumn column, BulkMode mode, string amount)
    {
        if (mode == BulkMode.Set)
        {
            return amount;
        }

        CellValidator.TryNumber(Value(row.Table, row.Id, column.Name), out var current);
        CellValidator.TryNumber(amount, out var by);
        var next = mode == BulkMode.Percent ? current * (1 + by / 100d) : current + by;
        if (column.IsInteger)
        {
            next = Math.Round(next, MidpointRounding.AwayFromZero);
        }

        return CellValidator.Format(column, next);
    }

    private CellSetResult Evaluate(string table, int id, string field, string text)
    {
        var row = new RowRef(table, id);
        var column = Column(table, field);
        if (IsExternal(row))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.ReadOnlyRow, true, table + "/" + Key(id))]);
        }

        if (!_kinds.TryGetValue(table, out var kind) || column is null || Source(row) is not { } source || !source.ContainsKey(field))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.NoSuchCell, true, table + "/" + Key(id) + "/" + field)]);
        }

        var result = CellValidator.EvaluateField(column, text, _observed.GetValueOrDefault(Observe(table, field)));
        if (result.Errors.Count > 0 || !column.Editable)
        {
            return result;
        }

        CellValidator.TryNumber(result.Value, out var number);
        var issues = result.Issues.ToList();
        var isItem = kind.ItemFields.Contains(field, StringComparer.Ordinal);
        if (isItem)
        {
            issues.RemoveAll(issue => issue.Code is CellIssueCode.BelowBaseline or CellIssueCode.AboveBaseline);
        }

        if (_limits(kind, field) is { } limit)
        {
            issues.RemoveAll(issue => issue.Code is CellIssueCode.BelowBaseline or CellIssueCode.AboveBaseline);
            if (number < limit.Min || number > limit.Max)
            {
                issues.Add(new CellIssue(CellIssueCode.OutOfRange, true, limit.Min.ToString(CultureInfo.InvariantCulture) + ".." + limit.Max.ToString(CultureInfo.InvariantCulture)));
                return result with { Issues = issues };
            }
        }

        if (isItem && number > 0 && ItemExists is { } exists && !exists((int)number))
        {
            issues.Add(new CellIssue(CellIssueCode.UnknownItem, false, result.Value));
        }

        if (Rules is { } rules)
        {
            issues.AddRange(rules(this, row, field, number));
        }

        return result with { Issues = issues };
    }

    private void Write(string table, int id, string field, string value)
    {
        var original = Original(table, id, field);
        var same = string.Equals(value, original, StringComparison.Ordinal) || CellValidator.SameNumber(value, original) && Column(table, field)?.IsText != true;
        if (same)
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
