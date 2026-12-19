using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public sealed record ItemListItem(string Table, int Id, string Name, int Class, int Type, int SubType, int MinLevel, uint JobFlags, bool HasChanges, bool IsClone, string IconFile, int IconBundle)
{
    public bool IsExternal { get; init; }
}

public sealed record ItemDiffEntry(string Table, int Id, string Field, string Original, string Changed);

public sealed record ItemFilter
{
    public string? Query { get; init; }

    public int? Type { get; init; }

    public int? Job { get; init; }

    public int? MinLevel { get; init; }

    public int? MaxLevel { get; init; }

    public bool ChangedOnly { get; init; }

    public bool WearableOnly { get; init; }
}

public sealed record ItemCloneResult(bool Done, string Table, int Id, CellIssueCode? Problem);

public sealed record ItemIcon(string File, int Bundle);

public enum ItemPictureSlot
{
    Icon,
    Detail,
    Shop,
}

public sealed partial class ItemEditorSession
{
    public const int CloneIdFrom = 100_000;

    public const int CloneIdTo = 399_999;

    public const string KeyField = "ID";

    public const string NameField = "Name";

    public const string CommentField = "Comment";

    private const int UndoDepth = 200;

    private readonly TranslationOverrides _names;

    private readonly Dictionary<string, List<CellColumn>> _columns = new(StringComparer.Ordinal);

    private readonly Dictionary<string, SortedDictionary<int, IReadOnlyDictionary<string, string>>> _rows = new(StringComparer.Ordinal);

    private readonly Dictionary<string, ColumnObservation> _observed = new(StringComparer.Ordinal);

    private readonly List<(long From, long To)> _reserved;

    private readonly HashSet<(string Table, int Id)> _external = [];

    private readonly Dictionary<string, HashSet<int>> _gear = new(StringComparer.Ordinal);

    private readonly List<OverridePack> _undo = [];

    private readonly List<OverridePack> _redo = [];

    private OverridePack _draft;

    private readonly object _derivedLock = new();

    private ItemDerived? _derived;

    public ItemEditorSession(LibConfigXmlReader baseline, OverridePack? pack = null, IEnumerable<(long From, long To)>? reserved = null, LibConfigXmlReader? extended = null)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        var raw = (extended ?? baseline).WithItemOverrides(PackOverrides.None);
        var plain = extended is null ? null : baseline.WithItemOverrides(PackOverrides.None);
        _names = baseline.Overrides;
        _draft = pack?.Clone() ?? new OverridePack();
        _reserved = [.. reserved ?? []];
        var numbers = new Dictionary<string, (double Min, double Max)>(StringComparer.Ordinal);
        var lengths = new Dictionary<string, int>(StringComparer.Ordinal);
        var values = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var table in ItemNames.EditableTables)
        {
            var columns = raw.LoadTableFields(table).Select(field => new CellColumn(field.Name, field.DataType, field.IsKey)).ToList();
            if (columns.Count == 0)
            {
                continue;
            }

            if (ItemNames.Tables.Contains(table, StringComparer.Ordinal))
            {
                columns.Add(new CellColumn(ItemCashRewards.Field, "INT", false));
            }

            _columns[table] = columns;
            var rows = new SortedDictionary<int, IReadOnlyDictionary<string, string>>();
            foreach (var loaded in raw.LoadRawRows(table))
            {
                var row = ItemNames.Tables.Contains(table, StringComparer.Ordinal) ? new Dictionary<string, string>(loaded, StringComparer.Ordinal) { [ItemCashRewards.Field] = "0" } : loaded;
                if (row.TryGetValue(KeyField, out var key) && int.TryParse(key.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                {
                    rows[id] = row;
                }

                foreach (var column in columns.Where(column => !column.IsKey))
                {
                    if (!row.TryGetValue(column.Name, out var text))
                    {
                        continue;
                    }

                    if (column.Editable && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                    {
                        numbers[column.Name] = numbers.TryGetValue(column.Name, out var seen) ? (Math.Min(seen.Min, number), Math.Max(seen.Max, number)) : (number, number);
                    }
                    else if (column.IsText)
                    {
                        lengths[column.Name] = Math.Max(lengths.GetValueOrDefault(column.Name), text.Length);
                    }
                    else if (column.IsEnum)
                    {
                        if (!values.TryGetValue(column.Name, out var set))
                        {
                            set = new HashSet<string>(StringComparer.Ordinal);
                            values[column.Name] = set;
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
                    if (row.TryGetValue(KeyField, out var key) && int.TryParse(key.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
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

        foreach (var gear in ItemNames.GearTables)
        {
            var ids = new HashSet<int>();
            foreach (var row in raw.LoadRawRows(gear))
            {
                if (row.TryGetValue(ItemNames.GearKeyField, out var key) && int.TryParse(key.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                {
                    ids.Add(id);
                }
            }

            _gear[gear] = ids;
        }

        foreach (var name in _columns.Values.SelectMany(list => list).Select(column => column.Name).Distinct(StringComparer.Ordinal))
        {
            if (name == ItemCashRewards.Field)
            {
                _observed[name] = new ColumnObservation(new CellRange(0, ItemCashRewards.MaxAmount), 0, new HashSet<string>());
                continue;
            }

            _observed[name] = new ColumnObservation(
                numbers.TryGetValue(name, out var range) ? new CellRange(range.Min, range.Max) : null,
                lengths.GetValueOrDefault(name),
                values.TryGetValue(name, out var enums) ? enums : new HashSet<string>());
        }
    }

    public OverridePack Pack => _draft;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public int ChangeCount => _draft.Count;

    public IReadOnlyList<string> Tables => [.. ItemNames.Tables.Where(_rows.ContainsKey)];

    public IReadOnlyList<CellColumn> Columns(string table) => _columns.TryGetValue(table, out var list) ? list : [];

    public CellColumn? Column(string table, string field) => Columns(table).FirstOrDefault(column => string.Equals(column.Name, field, StringComparison.Ordinal));

    public bool Exists(string table, int id) => Source(table, id) is not null;

    public IReadOnlyList<string> GearTablesOf(int id) =>
        [.. ItemNames.GearTables.Where(gear => _gear.TryGetValue(gear, out var ids) && ids.Contains(id) || _draft.IsAdded(gear, Key(id)))];

    public bool IsClone(string table, int id) => _draft.IsAdded(table, Key(id));

    public bool IsExternal(string table, int id) => _external.Contains((table, id));

    public int ExternalCount => _external.Count;

    public int Count => ItemNames.Tables.Where(_rows.ContainsKey).Sum(table => _rows[table].Count) + _draft.AddedRows.Count(row => ItemNames.Tables.Contains(row.Table, StringComparer.Ordinal));

    public IReadOnlyList<int> Types => Derived().Types ??= [.. All().Select(item => item.Type).Distinct().Order()];

    public IReadOnlyList<ItemListItem> Search(ItemFilter? filter = null)
    {
        filter ??= new ItemFilter();
        var terms = (filter.Query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var found = new List<ItemListItem>();
        foreach (var item in All())
        {
            if (filter.Type is { } type && item.Type != type
                || filter.WearableOnly && !EquipmentFields.IsWearable(item.Type)
                || filter.Job is { } job && !Wears(item.JobFlags, job)
                || filter.MinLevel is { } low && item.MinLevel < low
                || filter.MaxLevel is { } high && item.MinLevel > high
                || filter.ChangedOnly && !item.HasChanges
                || !terms.All(term => item.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || item.Id.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.Ordinal)))
            {
                continue;
            }

            found.Add(item);
        }

        return found;
    }

    public static bool Wears(uint flags, int job) => flags == 0 || job is >= 1 and <= 32 && (flags & (1u << (job - 1))) != 0;

    public ItemListItem? Find(string table, int id) => Describe(table, id);

    public ItemListItem? FindAny(int id)
    {
        foreach (var table in ItemNames.Tables)
        {
            if (Describe(table, id) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    public string Original(string table, int id, string field) =>
        Source(table, id) is { } row && row.TryGetValue(field, out var value) ? (field == KeyField ? Key(id) : value) : string.Empty;

    public string Value(string table, int id, string field) =>
        _draft.TryGet(table, Key(id), field, out var changed) ? changed : Original(table, id, field);

    public string Name(string table, int id)
    {
        var shown = _names.Apply(table, id, NameField, Original(table, id, NameField));
        return _draft.TryGet(table, Key(id), NameField, out var changed) ? changed : shown.Trim();
    }

    public string Comment(string table, int id)
    {
        var shown = _names.Apply(table, id, CommentField, Original(table, id, CommentField));
        return _draft.TryGet(table, Key(id), CommentField, out var changed) ? changed : shown;
    }

    public bool IsChanged(string table, int id, string field) => _draft.Has(table, Key(id), field);

    public bool HasChanges(string table, int id) => IsClone(table, id) || _draft.TryGetRow(table, Key(id), out _) || _draft.TryGetRow(ItemNames.AttributeTable, Key(id), out _) || _draft.IsAdded(ItemNames.AttributeTable, Key(id));

    public ItemIcon IconOf(string table, int id)
    {
        var icon = PictureOf(table, id, ItemPictureSlot.Icon);
        return icon.File.Length > 0 ? icon : new ItemIcon(Value(table, id, "FileName").Trim(), BundleOf(Value(table, id, "BundleNum")));
    }

    public ItemIcon PictureOf(string table, int id, ItemPictureSlot slot)
    {
        var (fileField, bundleField) = FieldsOf(slot);
        return new ItemIcon(Value(table, id, fileField).Trim(), BundleOf(Value(table, id, bundleField)));
    }

    public IReadOnlyList<(string File, int Bundle)> PictureRefs(ItemPictureSlot slot)
    {
        var (fileField, bundleField) = FieldsOf(slot);
        var found = new List<(string File, int Bundle)>();
        foreach (var rows in _rows.Values)
        {
            foreach (var row in rows.Values)
            {
                if (row.TryGetValue(fileField, out var file) && file.Trim() is { Length: > 0 } name)
                {
                    found.Add((name, row.TryGetValue(bundleField, out var bundle) ? BundleOf(bundle) : 0));
                }
            }
        }

        return found;
    }

    public bool PictureChanged(string table, int id, ItemPictureSlot slot)
    {
        var (fileField, bundleField) = FieldsOf(slot);
        return IsChanged(table, id, fileField) || IsChanged(table, id, bundleField);
    }

    public CellSetResult SetIcon(string table, int id, string file, int bundle) => SetPicture(table, id, ItemPictureSlot.Icon, file, bundle);

    public CellSetResult SetPicture(string table, int id, ItemPictureSlot slot, string file, int bundle)
    {
        var (fileField, bundleField) = FieldsOf(slot);
        var number = bundle.ToString(CultureInfo.InvariantCulture);
        var plan = new List<(string Field, string Value)> { (fileField, file), (bundleField, number) };
        if (slot == ItemPictureSlot.Icon)
        {
            plan.Add(("FileName", file));
            plan.Add(("BundleNum", number));
        }

        var results = plan.Select(item => (item.Field, Result: Evaluate(table, id, item.Field, item.Value))).ToList();
        foreach (var item in results)
        {
            if (item.Result.Errors.Count > 0)
            {
                return item.Result;
            }
        }

        var before = _draft.Clone();
        foreach (var (field, result) in results)
        {
            Write(table, id, field, result.Value);
        }

        Remember(before);
        return results[0].Result with { Stored = true };
    }

    private static (string File, string Bundle) FieldsOf(ItemPictureSlot slot) => slot switch
    {
        ItemPictureSlot.Detail => ("CmtFileName", "CmtBundleNum"),
        ItemPictureSlot.Shop => ("ShopFileName", "ShopBundleNum"),
        _ => ("InvFileName", "InvBundleNum"),
    };

    private static int BundleOf(string text) => int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : 0;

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

    public int RevertItem(string table, int id)
    {
        var key = Key(id);
        var before = _draft.Clone();
        var reverted = RevertWhere(cell => cell.Row == key && (cell.Table == table || cell.Table == ItemNames.AttributeTable), remember: false);
        if (!IsClone(table, id) && _draft.RemoveRow(ItemNames.AttributeTable, key))
        {
            reverted++;
        }

        if (reverted > 0)
        {
            Remember(before);
        }

        return reverted;
    }

    public int RevertAll()
    {
        var before = _draft.Clone();
        var reverted = RevertWhere(_ => true, remember: false);
        foreach (var gear in ItemNames.GearTables)
        {
            foreach (var row in _draft.AddedIn(gear))
            {
                if (!ItemNames.Tables.Any(table => _draft.IsAdded(table, row.Key)) && _draft.RemoveRow(gear, row.Key))
                {
                    reverted++;
                }
            }
        }

        foreach (var row in _draft.AddedIn(ItemNames.AttributeTable))
        {
            if (!ItemNames.Tables.Any(table => _draft.IsAdded(table, row.Key)) && _draft.RemoveRow(ItemNames.AttributeTable, row.Key))
            {
                reverted++;
            }
        }

        if (reverted > 0)
        {
            Remember(before);
        }

        return reverted;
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

    public IReadOnlyList<ItemDiffEntry> Diff(string? table = null, int? id = null)
    {
        var entries = new List<ItemDiffEntry>();
        foreach (var cell in _draft.Cells)
        {
            if (!int.TryParse(cell.Row, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) || !_rows.ContainsKey(cell.Table) || table is not null && cell.Table != table || id is { } wanted && number != wanted)
            {
                continue;
            }

            entries.Add(new ItemDiffEntry(cell.Table, number, cell.Field, Original(cell.Table, number, cell.Field), cell.Value));
        }

        return entries;
    }

    public bool IsFreeId(int id) =>
        id is >= CloneIdFrom and <= CloneIdTo && !ItemNames.Tables.Any(table => _rows.TryGetValue(table, out var rows) && rows.ContainsKey(id)) && !_draft.AddedRows.Any(row => row.Key == Key(id)) && !_reserved.Any(range => id >= range.From && id <= range.To);

    public int? NextFreeId(int from = CloneIdFrom)
    {
        for (var id = Math.Max(from, CloneIdFrom); id <= CloneIdTo; id++)
        {
            if (IsFreeId(id))
            {
                return id;
            }
        }

        return null;
    }

    public ItemCloneResult Clone(string table, int sourceId, int? newId = null)
    {
        if (Describe(table, sourceId) is null)
        {
            return new ItemCloneResult(false, table, 0, CellIssueCode.NoSuchCell);
        }

        if (IsExternal(table, sourceId))
        {
            return new ItemCloneResult(false, table, 0, CellIssueCode.ReadOnlyRow);
        }

        var id = newId ?? NextFreeId();
        if (id is not { } chosen)
        {
            return new ItemCloneResult(false, table, 0, CellIssueCode.OutOfRange);
        }

        if (!IsFreeId(chosen))
        {
            return new ItemCloneResult(false, table, chosen, CellIssueCode.OutOfRange);
        }

        var like = _draft.TryGetAdded(table, Key(sourceId), out var origin) ? origin : Key(sourceId);
        var before = _draft.Clone();
        _draft.AddRow(table, Key(chosen), like);
        if (_draft.TryGetRow(table, Key(sourceId), out var edits))
        {
            foreach (var (field, value) in edits)
            {
                _draft.SetOriginal(table, Key(chosen), field, Original(table, chosen, field));
                _draft.Set(table, Key(chosen), field, value);
            }
        }

        if (Column(table, EquipmentFields.PivotField) is not null && Value(table, sourceId, EquipmentFields.EquipFileField).Trim().Length > 0 && Wide(Value(table, sourceId, EquipmentFields.PivotField)) == 0)
        {
            _draft.SetOriginal(table, Key(chosen), EquipmentFields.PivotField, Original(table, chosen, EquipmentFields.PivotField));
            _draft.Set(table, Key(chosen), EquipmentFields.PivotField, Key(sourceId));
        }

        if (HasAttributes(sourceId))
        {
            var attributeLike = _draft.TryGetAdded(ItemNames.AttributeTable, Key(sourceId), out var attributeOrigin) ? attributeOrigin : Key(sourceId);
            _draft.AddRow(ItemNames.AttributeTable, Key(chosen), attributeLike);
            if (_draft.TryGetRow(ItemNames.AttributeTable, Key(sourceId), out var attributeEdits))
            {
                foreach (var (field, value) in attributeEdits)
                {
                    _draft.SetOriginal(ItemNames.AttributeTable, Key(chosen), field, Original(ItemNames.AttributeTable, chosen, field));
                    _draft.Set(ItemNames.AttributeTable, Key(chosen), field, value);
                }
            }
        }

        foreach (var gear in GearTablesOf(sourceId))
        {
            var gearLike = _draft.TryGetAdded(gear, Key(sourceId), out var gearOrigin) ? gearOrigin : Key(sourceId);
            _draft.AddRow(gear, Key(chosen), gearLike);
        }

        Remember(before);
        return new ItemCloneResult(true, table, chosen, null);
    }

    public bool DeleteClone(string table, int id)
    {
        if (!IsClone(table, id))
        {
            return false;
        }

        var before = _draft.Clone();
        _draft.RemoveRow(table, Key(id));
        _draft.RemoveRow(ItemNames.AttributeTable, Key(id));
        foreach (var gear in ItemNames.GearTables)
        {
            _draft.RemoveRow(gear, Key(id));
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

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);

    private IReadOnlyList<ItemListItem> All() => Derived().All;

    private ItemDerived Derived()
    {
        lock (_derivedLock)
        {
            var stamp = _draft.Stamp;
            if (_derived is null || _derived.Stamp != stamp)
            {
                _derived = new ItemDerived(stamp, [.. Enumerate()]);
            }

            return _derived;
        }
    }

    private IEnumerable<ItemListItem> Enumerate()
    {
        foreach (var table in ItemNames.Tables)
        {
            if (!_rows.TryGetValue(table, out var rows))
            {
                continue;
            }

            foreach (var id in rows.Keys)
            {
                yield return Describe(table, id)!;
            }

            foreach (var added in _draft.AddedIn(table))
            {
                if (int.TryParse(added.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && Describe(table, id) is { } item)
                {
                    yield return item;
                }
            }
        }
    }

    private ItemListItem? Describe(string table, int id)
    {
        if (Source(table, id) is null)
        {
            return null;
        }

        var icon = IconOf(table, id);
        return new ItemListItem(table, id, Name(table, id), Number(table, id, "Class"), Number(table, id, "Type"), Number(table, id, "SubType"), Number(table, id, "MinLevel"), Flags(Value(table, id, "ChrTypeFlags")), HasChanges(table, id), IsClone(table, id), icon.File, icon.Bundle) { IsExternal = IsExternal(table, id) };
    }

    private int Number(string table, int id, string field) =>
        int.TryParse(Value(table, id, field).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private static uint Flags(string text)
    {
        uint flags = 0;
        foreach (var part in text.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (uint.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var bit))
            {
                flags |= bit;
            }
        }

        return flags;
    }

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

    private CellSetResult Evaluate(string table, int id, string field, string text)
    {
        var column = Column(table, field);
        if (IsExternal(table, id))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.ReadOnlyRow, true, table + "/" + Key(id))]);
        }

        if (column is null || Source(table, id) is not { } row || !row.ContainsKey(field))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.NoSuchCell, true, table + "/" + Key(id) + "/" + field)]);
        }

        var result = CellValidator.EvaluateField(column, text, _observed.GetValueOrDefault(field));
        if (field == ItemCashRewards.Field && result.Errors.Count == 0 && (!long.TryParse(result.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var cash) || cash is < 0 or > ItemCashRewards.MaxAmount))
        {
            return new CellSetResult(false, string.Empty, [.. result.Issues, new CellIssue(CellIssueCode.OutOfRange, true, field)]);
        }

        return result;
    }

    private void Write(string table, int id, string field, string value)
    {
        var original = Original(table, id, field);
        if (string.Equals(value, original, StringComparison.Ordinal) || CellValidator.SameNumber(value, original) && Column(table, field)?.IsText != true)
        {
            _draft.Remove(table, Key(id), field);
        }
        else
        {
            _draft.SetOriginal(table, Key(id), field, original);
            _draft.Set(table, Key(id), field, value);
        }
    }

    private int RevertWhere(Func<OverrideCell, bool> match, bool remember)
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

        if (remember)
        {
            Remember(before);
        }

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

internal sealed class ItemDerived(long stamp, IReadOnlyList<ItemListItem> all)
{
    public long Stamp { get; } = stamp;

    public IReadOnlyList<ItemListItem> All { get; } = all;

    public IReadOnlyList<int>? Types { get; set; }

    public IReadOnlyList<int>? EquipTypes { get; set; }

    public Dictionary<int, List<ItemLookCandidate>>? Looks { get; set; }

    public Dictionary<int, List<EquipSetInfo>>? Sets { get; set; }
}

internal sealed record ItemLookCandidate(ItemListItem Item, string File, int Pivot, string Part, int Palette, string Hide);

