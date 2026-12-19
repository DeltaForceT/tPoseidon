using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public sealed record BoxEntry(int Slot, int ItemId, int Weight, int Count);

public sealed record BoxListItem(
    int Id,
    string Name,
    BoxKind Kind,
    int Rewards,
    long TotalWeight,
    int Draws,
    int DrawType,
    bool HasChanges,
    bool IsClone)
{
    public bool IsExternal { get; init; }

    public int OwnerId { get; init; }
}

public sealed record BoxDiffEntry(string Table, int Id, string Field, string Original, string Changed);

public sealed record BoxFilter
{
    public string? Query { get; init; }

    public BoxKind? Kind { get; init; }

    public int? ItemId { get; init; }

    public bool ChangedOnly { get; init; }
}

public sealed record BoxCloneResult(bool Done, int Id, CellIssueCode? Problem);

public sealed record BoxEntryResult(bool Done, int Slot, CellIssueCode? Problem);

public enum BoxBulkMode
{
    Percent,
    Add,
    Set,
}

public sealed record BoxBulkResult(int Changed, int Skipped, IReadOnlyList<CellIssue> Issues);

public enum BoxUseRole
{
    Reward,
    Selector,
    Key,
    Link,
}

public sealed record BoxUse(BoxListItem Box, BoxUseRole Role, double Percent, int Count);

public sealed record BoxLink(string Field, int PresentId);

public sealed partial class BoxEditorSession
{
    private const int UndoDepth = 200;

    private readonly Dictionary<string, List<CellColumn>> _columns = new(StringComparer.Ordinal);

    private readonly Dictionary<string, SortedDictionary<int, IReadOnlyDictionary<string, string>>> _rows = new(StringComparer.Ordinal);

    private readonly Dictionary<string, ColumnObservation> _observed = new(StringComparer.Ordinal);

    private readonly List<(string Table, long From, long To)> _reserved;

    private readonly HashSet<(string Table, int Id)> _external = [];

    private readonly List<OverridePack> _undo = [];

    private readonly List<OverridePack> _redo = [];

    private OverridePack _draft;

    private readonly StampCache<Dictionary<int, int>> _owners = new();

    private readonly StampCache<Dictionary<int, List<BoxUse>>> _uses = new();

    public BoxEditorSession(LibConfigXmlReader baseline, OverridePack? pack = null, IEnumerable<(string Table, long From, long To)>? reserved = null, LibConfigXmlReader? extended = null)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        var raw = (extended ?? baseline).WithItemOverrides(PackOverrides.None);
        var plain = extended is null ? null : baseline.WithItemOverrides(PackOverrides.None);
        _draft = pack?.Clone() ?? new OverridePack();
        _reserved = [.. reserved ?? []];
        var numbers = new Dictionary<string, (double Min, double Max)>(StringComparer.Ordinal);
        var lengths = new Dictionary<string, int>(StringComparer.Ordinal);
        var values = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var table in BoxNames.Tables)
        {
            var keyField = BoxNames.KeyFields[table];
            var columns = raw.LoadTableFields(table).Select(field => new CellColumn(field.Name, field.DataType, field.IsKey)).ToList();
            if (columns.Count == 0)
            {
                continue;
            }

            _columns[table] = columns;
            var rows = new SortedDictionary<int, IReadOnlyDictionary<string, string>>();
            foreach (var row in raw.LoadRawRows(table))
            {
                if (row.TryGetValue(keyField, out var key) && int.TryParse(key.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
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
            if (plain is not null)
            {
                var own = new HashSet<int>();
                foreach (var row in plain.LoadRawRows(table))
                {
                    if (row.TryGetValue(keyField, out var key) && int.TryParse(key.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                    {
                        own.Add(id);
                    }
                }

                foreach (var id in rows.Keys.Where(id => !own.Contains(id)))
                {
                    _external.Add((table, id));
                }
            }
        }

        foreach (var table in _columns.Keys)
        {
            foreach (var column in _columns[table])
            {
                var name = Observe(table, column.Name);
                _observed[name] = new ColumnObservation(
                    numbers.TryGetValue(name, out var range) ? new CellRange(range.Min, range.Max) : null,
                    lengths.GetValueOrDefault(name),
                    values.TryGetValue(name, out var enums) ? enums : new HashSet<string>());
            }
        }

        LoadSpecies(raw);
    }

    public Func<int, string>? ItemName { get; set; }

    public Func<int, bool>? ItemExists { get; set; }

    public OverridePack Pack => _draft;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public int ChangeCount => _draft.Cells.Count(cell => IsOurs(cell.Table)) + _draft.AddedRows.Count(row => IsOurs(row.Table));

    public int Count => Ids().Count;

    public int ExternalCount => _external.Count;

    public IReadOnlyList<CellColumn> Columns(string table) => _columns.TryGetValue(table, out var list) ? list : [];

    public CellColumn? Column(string table, string field) => Columns(table).FirstOrDefault(column => string.Equals(column.Name, field, StringComparison.Ordinal));

    public bool HasRow(string table, int id) => Source(table, id) is not null;

    public bool Exists(int id) => BoxNames.RowTables.Any(table => HasRow(table, id));

    public bool IsClone(int id) => BoxNames.RowTables.Any(table => _draft.IsAdded(table, Key(id)));

    public bool IsExternal(int id) => BoxNames.RowTables.Any(table => _external.Contains((table, id)));

    public bool IsRowExternal(string table, int id) => _external.Contains((table, id));

    public IReadOnlyList<BoxListItem> Search(BoxFilter? filter = null)
    {
        filter ??= new BoxFilter();
        var terms = (filter.Query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var owners = Owners();
        var found = new List<BoxListItem>();
        foreach (var id in Ids())
        {
            var item = Describe(id, owners);
            if (item is null
                || filter.Kind is { } kind && item.Kind != kind
                || filter.ChangedOnly && !item.HasChanges
                || filter.ItemId is { } wanted && !Holds(id, wanted)
                || !terms.All(term => Matches(item, term)))
            {
                continue;
            }

            found.Add(item);
        }

        return found;
    }

    public BoxListItem? Find(int id) => Describe(id, Owners());

    public IReadOnlyList<BoxEntry> Entries(int id)
    {
        var entries = new List<BoxEntry>();
        if (!HasRow(BoxNames.PresentTable, id))
        {
            return entries;
        }

        for (var slot = 0; slot < BoxNames.Slots; slot++)
        {
            var item = Number(BoxNames.PresentTable, id, BoxNames.DropField(slot));
            if (item > 0)
            {
                entries.Add(new BoxEntry(slot, item, Number(BoxNames.PresentTable, id, BoxNames.WeightField(slot)), Number(BoxNames.PresentTable, id, BoxNames.CountOf(slot))));
            }
        }

        return entries;
    }

    public long TotalWeight(int id) => Entries(id).Sum(entry => (long)Math.Max(0, entry.Weight));

    public double Percent(int id, int slot)
    {
        var entries = Entries(id);
        var total = entries.Sum(entry => (long)Math.Max(0, entry.Weight));
        return entries.FirstOrDefault(entry => entry.Slot == slot) is { } found && total > 0 ? Math.Max(0, found.Weight) * 100d / total : 0;
    }

    public int Draws(int id) => Number(BoxNames.PresentTable, id, BoxNames.DrawsField);

    public int DrawType(int id) => Number(BoxNames.PresentTable, id, BoxNames.TypeField);

    public IReadOnlyList<BoxLink> LinksOf(int id)
    {
        var links = new List<BoxLink>();
        if (HasRow(BoxNames.BonusTable, id))
        {
            foreach (var field in new[] { BoxNames.PickField, BoxNames.UnpickField })
            {
                if (Number(BoxNames.BonusTable, id, field) is var target and > 0)
                {
                    links.Add(new BoxLink(field, target));
                }
            }
        }

        if (HasRow(BoxNames.KeyboxTable, id))
        {
            foreach (var field in new[] { BoxNames.NormalField, BoxNames.RareAField, BoxNames.RareBField })
            {
                if (Number(BoxNames.KeyboxTable, id, field) is var target and > 0)
                {
                    links.Add(new BoxLink(field, target));
                }
            }
        }

        return links;
    }

    public IReadOnlyList<int> KeyItemsOf(int id) => HasRow(BoxNames.KeyboxTable, id) ? BoxNames.KeyItems(Value(BoxNames.KeyboxTable, id, BoxNames.KeysField)) : [];

    public int RewardCount(int id)
    {
        var seen = new HashSet<int>(Entries(id).Select(entry => entry.ItemId));
        foreach (var link in LinksOf(id))
        {
            foreach (var entry in Entries(link.PresentId))
            {
                seen.Add(entry.ItemId);
            }
        }

        return seen.Count;
    }

    public bool IsBox(int id) => Exists(id) && Describe(id, Owners()) is { Kind: not BoxKind.Part };

    public IReadOnlyList<BoxUse> Using(int itemId)
    {
        if (itemId <= 0)
        {
            return [];
        }

        var index = _uses.Get(_draft.Stamp, BuildUses);
        return index.TryGetValue(itemId, out var found) ? found : [];
    }

    private Dictionary<int, List<BoxUse>> BuildUses()
    {
        var built = new Dictionary<int, List<BoxUse>>();
        void Add(int itemId, BoxUse use)
        {
            if (!built.TryGetValue(itemId, out var list))
            {
                list = [];
                built[itemId] = list;
            }

            list.Add(use);
        }

        var owners = Owners();
        foreach (var id in Ids())
        {
            if (Describe(id, owners) is not { } box)
            {
                continue;
            }

            var entries = Entries(id);
            var total = entries.Sum(entry => (long)Math.Max(0, entry.Weight));
            foreach (var entry in entries)
            {
                Add(entry.ItemId, new BoxUse(box, BoxUseRole.Reward, total > 0 ? Math.Max(0, entry.Weight) * 100d / total : 0, Math.Max(1, entry.Count)));
            }

            if (HasRow(BoxNames.BonusTable, id) && Number(BoxNames.BonusTable, id, BoxNames.SelectField) is var selector and > 0)
            {
                Add(selector, new BoxUse(box, BoxUseRole.Selector, 0, 1));
            }

            foreach (var key in KeyItemsOf(id).Distinct())
            {
                Add(key, new BoxUse(box, BoxUseRole.Key, 0, 1));
            }
        }

        return built;
    }

    public string Original(string table, int id, string field)
    {
        var key = KeyOf(table);
        return Source(table, id) is { } row && row.TryGetValue(field, out var value) ? (field == key ? Key(id) : value) : string.Empty;
    }

    public string Value(string table, int id, string field) =>
        _draft.TryGet(table, Key(id), field, out var changed) ? changed : Original(table, id, field);

    public bool IsChanged(string table, int id, string field) => _draft.Has(table, Key(id), field);

    public bool HasChanges(int id) => BoxNames.BoxOnlyTables.Any(table => IsClone(table, id) || _draft.TryGetRow(table, Key(id), out _));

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

    public BoxEntryResult AddEntry(int id, int itemId, int weight, int count)
    {
        if (!HasRow(BoxNames.PresentTable, id))
        {
            return new BoxEntryResult(false, -1, CellIssueCode.NoSuchCell);
        }

        if (IsRowExternal(BoxNames.PresentTable, id))
        {
            return new BoxEntryResult(false, -1, CellIssueCode.ReadOnlyRow);
        }

        var slot = Enumerable.Range(0, BoxNames.Slots).FirstOrDefault(index => Number(BoxNames.PresentTable, id, BoxNames.DropField(index)) <= 0, -1);
        if (slot < 0)
        {
            return new BoxEntryResult(false, -1, CellIssueCode.OutOfRange);
        }

        if (itemId <= 0 || weight is < 0 or > BoxNames.WeightLimit || count is < 0 or > BoxNames.CountLimit)
        {
            return new BoxEntryResult(false, -1, CellIssueCode.OutOfRange);
        }

        var before = _draft.Clone();
        Write(BoxNames.PresentTable, id, BoxNames.DropField(slot), Key(itemId));
        Write(BoxNames.PresentTable, id, BoxNames.WeightField(slot), Key(weight));
        Write(BoxNames.PresentTable, id, BoxNames.CountOf(slot), Key(count));
        Remember(before);
        return new BoxEntryResult(true, slot, null);
    }

    public bool RemoveEntry(int id, int slot)
    {
        if (!HasRow(BoxNames.PresentTable, id) || IsRowExternal(BoxNames.PresentTable, id) || Entries(id).All(entry => entry.Slot != slot))
        {
            return false;
        }

        var kept = Entries(id).Where(entry => entry.Slot != slot).ToList();
        var before = _draft.Clone();
        for (var index = 0; index < BoxNames.Slots; index++)
        {
            var entry = index < kept.Count ? kept[index] : null;
            Write(BoxNames.PresentTable, id, BoxNames.DropField(index), Key(entry?.ItemId ?? 0));
            Write(BoxNames.PresentTable, id, BoxNames.WeightField(index), Key(entry?.Weight ?? 0));
            Write(BoxNames.PresentTable, id, BoxNames.CountOf(index), Key(entry?.Count ?? 0));
        }

        Remember(before);
        return true;
    }

    public BoxBulkResult Bulk(IEnumerable<int> boxes, string field, BoxBulkMode mode, string amount)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        if (!CellValidator.TryNumber(amount, out var by))
        {
            return new BoxBulkResult(0, 0, [new CellIssue(CellIssueCode.NotANumber, true, amount ?? string.Empty)]);
        }

        var weights = string.Equals(field, BoxNames.AllWeights, StringComparison.Ordinal);
        var counts = string.Equals(field, BoxNames.AllCounts, StringComparison.Ordinal);
        var draws = string.Equals(field, BoxNames.DrawsField, StringComparison.Ordinal);
        if (!weights && !counts && !draws)
        {
            return new BoxBulkResult(0, 0, []);
        }

        var before = _draft.Clone();
        var changed = 0;
        var skipped = 0;
        foreach (var id in boxes.Distinct())
        {
            if (!HasRow(BoxNames.PresentTable, id) || IsRowExternal(BoxNames.PresentTable, id))
            {
                skipped++;
                continue;
            }

            var touched = 0;
            if (draws)
            {
                touched += Rescale(id, BoxNames.DrawsField, mode, by, 0, BoxNames.DrawLimit) ? 1 : 0;
            }
            else
            {
                foreach (var entry in Entries(id))
                {
                    touched += weights
                        ? Rescale(id, BoxNames.WeightField(entry.Slot), mode, by, 0, BoxNames.WeightLimit) ? 1 : 0
                        : Rescale(id, BoxNames.CountOf(entry.Slot), mode, by, 1, BoxNames.CountLimit, 1) ? 1 : 0;
                }
            }

            if (touched == 0)
            {
                skipped++;
            }
            else
            {
                changed += touched;
            }
        }

        if (changed > 0)
        {
            Remember(before);
        }

        return new BoxBulkResult(changed, skipped, []);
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

    public int RevertBox(int id)
    {
        var key = Key(id);
        return RevertWhere(cell => cell.Row == key && IsOurs(cell.Table) && cell.Table != BoxNames.KeyRateTable && cell.Table != BoxNames.GiftTable);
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

    public IReadOnlyList<BoxDiffEntry> Diff(int? id = null)
    {
        var entries = new List<BoxDiffEntry>();
        foreach (var cell in _draft.Cells)
        {
            if (!IsOurs(cell.Table) || !int.TryParse(cell.Row, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) || id is { } wanted && (number != wanted || cell.Table == BoxNames.GiftTable))
            {
                continue;
            }

            entries.Add(new BoxDiffEntry(cell.Table, number, cell.Field, Original(cell.Table, number, cell.Field), cell.Value));
        }

        return entries;
    }

    public bool IsFreeId(int id) =>
        id >= 1
        && BoxNames.RowTables.All(table => !(_rows.TryGetValue(table, out var rows) && rows.ContainsKey(id)) && !_draft.IsAdded(table, Key(id)))
        && !_reserved.Any(range => BoxNames.RowTables.Contains(range.Table, StringComparer.Ordinal) && id >= range.From && id <= range.To);

    public int? NextFreeId(int from = 1)
    {
        var highest = Ids().DefaultIfEmpty(0).Max();
        for (var id = Math.Max(Math.Max(from, 1), highest + 1); id < int.MaxValue; id++)
        {
            if (IsFreeId(id))
            {
                return id;
            }
        }

        return null;
    }

    public BoxCloneResult Clone(int source, int? newId = null)
    {
        if (!Exists(source))
        {
            return new BoxCloneResult(false, 0, CellIssueCode.NoSuchCell);
        }

        if (IsExternal(source))
        {
            return new BoxCloneResult(false, 0, CellIssueCode.ReadOnlyRow);
        }

        var id = newId ?? NextFreeId();
        if (id is not { } chosen || !IsFreeId(chosen))
        {
            return new BoxCloneResult(false, newId ?? 0, CellIssueCode.OutOfRange);
        }

        var before = _draft.Clone();
        foreach (var table in BoxNames.RowTables.Where(table => HasRow(table, source)))
        {
            var like = _draft.TryGetAdded(table, Key(source), out var origin) ? origin : Key(source);
            _draft.AddRow(table, Key(chosen), like);
            if (_draft.TryGetRow(table, Key(source), out var edits))
            {
                foreach (var (field, value) in edits)
                {
                    _draft.SetOriginal(table, Key(chosen), field, Original(table, chosen, field));
                    _draft.Set(table, Key(chosen), field, value);
                }
            }
        }

        Remember(before);
        return new BoxCloneResult(true, chosen, null);
    }

    public bool DeleteClone(int id)
    {
        if (!IsClone(id))
        {
            return false;
        }

        var before = _draft.Clone();
        foreach (var table in BoxNames.RowTables)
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

    private static string Observe(string table, string field) => table + "/" + BoxNames.Family(field);

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static string KeyOf(string table) => BoxNames.KeyFields.GetValueOrDefault(table, "ID");

    private bool IsClone(string table, int id) => _draft.IsAdded(table, Key(id));

    private static bool IsOurs(string table) => BoxNames.Tables.Contains(table, StringComparer.Ordinal);

    private SortedSet<int> Ids()
    {
        var ids = new SortedSet<int>();
        foreach (var table in BoxNames.RowTables)
        {
            if (_rows.TryGetValue(table, out var rows))
            {
                ids.UnionWith(rows.Keys);
            }

            foreach (var added in _draft.AddedIn(table))
            {
                if (int.TryParse(added.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && Source(table, id) is not null)
                {
                    ids.Add(id);
                }
            }
        }

        return ids;
    }

    private Dictionary<int, int> Owners() => _owners.Get(_draft.Stamp, BuildOwners);

    private Dictionary<int, int> BuildOwners()
    {
        var owners = new Dictionary<int, int>();
        foreach (var table in new[] { BoxNames.BonusTable, BoxNames.KeyboxTable })
        {
            if (!_rows.TryGetValue(table, out var rows))
            {
                continue;
            }

            var ids = rows.Keys.Concat(_draft.AddedIn(table).Select(row => int.TryParse(row.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0)).Where(id => id > 0).Distinct();
            foreach (var id in ids)
            {
                var fields = table == BoxNames.BonusTable ? new[] { BoxNames.PickField, BoxNames.UnpickField } : [BoxNames.NormalField, BoxNames.RareAField, BoxNames.RareBField];
                foreach (var field in fields)
                {
                    if (Number(table, id, field) is var target and > 0 && target != id)
                    {
                        owners.TryAdd(target, id);
                    }
                }
            }
        }

        return owners;
    }

    private bool Holds(int id, int itemId) =>
        Entries(id).Any(entry => entry.ItemId == itemId)
        || LinksOf(id).Any(link => Entries(link.PresentId).Any(entry => entry.ItemId == itemId))
        || KeyItemsOf(id).Contains(itemId)
        || HasRow(BoxNames.BonusTable, id) && Number(BoxNames.BonusTable, id, BoxNames.SelectField) == itemId;

    private bool Matches(BoxListItem item, string term)
    {
        if (item.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || item.Id.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.Ordinal))
        {
            return true;
        }

        return ItemName is not null && Entries(item.Id).Any(entry => ItemName(entry.ItemId).Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    private BoxListItem? Describe(int id, Dictionary<int, int> owners)
    {
        if (!Exists(id))
        {
            return null;
        }

        var kind = HasRow(BoxNames.KeyboxTable, id) ? BoxKind.Key : HasRow(BoxNames.BonusTable, id) ? BoxKind.Random : owners.ContainsKey(id) ? BoxKind.Part : BoxKind.Gift;
        var entries = Entries(id);
        var name = ItemName?.Invoke(id) ?? string.Empty;
        return new BoxListItem(
            id,
            name,
            kind,
            kind == BoxKind.Key ? RewardCount(id) : entries.Count,
            entries.Sum(entry => (long)Math.Max(0, entry.Weight)),
            Draws(id),
            DrawType(id),
            HasChanges(id),
            IsClone(id))
        {
            IsExternal = IsExternal(id),
            OwnerId = owners.GetValueOrDefault(id),
        };
    }

    private int Number(string table, int id, string field) =>
        int.TryParse(Value(table, id, field).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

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

    private bool Rescale(int id, string field, BoxBulkMode mode, double by, int floor, int ceiling, int zeroAs = 0, string table = BoxNames.PresentTable)
    {
        var column = Column(table, field);
        if (column is null || !column.Writable)
        {
            return false;
        }

        CellValidator.TryNumber(Value(table, id, field), out var current);
        if (current == 0 && zeroAs > 0 && mode != BoxBulkMode.Set)
        {
            current = zeroAs;
        }

        var next = mode switch
        {
            BoxBulkMode.Percent => current * (1 + by / 100d),
            BoxBulkMode.Add => current + by,
            _ => by,
        };
        next = Math.Clamp(Math.Round(next, MidpointRounding.AwayFromZero), floor, ceiling);
        var text = CellValidator.Format(column, next);
        var currentText = Value(table, id, field);
        if (string.Equals(text, currentText, StringComparison.Ordinal) || CellValidator.SameNumber(text, currentText))
        {
            return true;
        }

        Write(table, id, field, text);
        return true;
    }

    private CellSetResult Evaluate(string table, int id, string field, string text)
    {
        if (table == BoxNames.GiftTable)
        {
            return EvaluateGift(id, field, text);
        }

        var column = Column(table, field);
        if (IsRowExternal(table, id))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.ReadOnlyRow, true, table + "/" + Key(id))]);
        }

        if (!IsOurs(table) || column is null || Source(table, id) is not { } row || !row.ContainsKey(field))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.NoSuchCell, true, table + "/" + Key(id) + "/" + field)]);
        }

        var result = CellValidator.EvaluateField(column, text, _observed.GetValueOrDefault(Observe(table, field)));
        if (result.Errors.Count > 0)
        {
            return result;
        }

        var issues = result.Issues.ToList();
        if (table == BoxNames.KeyboxTable && field == BoxNames.KeysField && !BoxNames.KeysValid(result.Value))
        {
            issues.Add(new CellIssue(CellIssueCode.NotANumber, true, result.Value));
            return result with { Issues = issues };
        }

        if (table == BoxNames.PresentTable && field == BoxNames.TypeField)
        {
            issues.RemoveAll(issue => issue.Code == CellIssueCode.UnseenValue);
            if (!int.TryParse(result.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var type))
            {
                issues.Add(new CellIssue(CellIssueCode.NotANumber, true, result.Value));
            }
            else if (type is < 0 or > BoxNames.InOrderType)
            {
                issues.Add(new CellIssue(CellIssueCode.OutOfRange, true, "0.." + BoxNames.InOrderType.ToString(CultureInfo.InvariantCulture)));
            }

            return result with { Issues = issues };
        }

        if (!column.Editable)
        {
            return result;
        }

        CellValidator.TryNumber(result.Value, out var number);
        var isItem = BoxNames.IsItemField(table, field);
        var isLink = BoxNames.IsLinkField(table, field);
        if (isItem || isLink || BoxNames.LimitOf(table, field) is { Max: > 1000000 })
        {
            issues.RemoveAll(issue => issue.Code is CellIssueCode.BelowBaseline or CellIssueCode.AboveBaseline);
        }

        if (BoxNames.LimitOf(table, field) is { } limit && (number < limit.Min || number > limit.Max))
        {
            issues.Add(new CellIssue(CellIssueCode.OutOfRange, true, limit.Min.ToString(CultureInfo.InvariantCulture) + ".." + limit.Max.ToString(CultureInfo.InvariantCulture)));
            return result with { Issues = issues };
        }

        if (number > 0 && (isItem && ItemExists is { } exists && !exists((int)number) || isLink && !LinkExists((int)number)))
        {
            issues.Add(new CellIssue(CellIssueCode.UnknownItem, false, result.Value));
        }

        return result with { Issues = issues };
    }

    private bool LinkExists(int id) => HasRow(BoxNames.PresentTable, id) || ItemExists is null || ItemExists(id);

    private void Write(string table, int id, string field, string value)
    {
        var original = Original(table, id, field);
        var same = string.Equals(value, original, StringComparison.Ordinal) || CellValidator.SameNumber(value, original) && Column(table, field)?.IsText != true
            || table == BoxNames.GiftTable && field == BoxNames.GiftJobsField && BoxNames.ParseMask(value) == BoxNames.ParseMask(original);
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
