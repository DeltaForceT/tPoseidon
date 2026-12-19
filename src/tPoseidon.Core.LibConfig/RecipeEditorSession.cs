using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public readonly record struct RecipeRef(string Table, int Id);

public sealed record RecipeIngredient(int ItemId, int Count, int Position);

public sealed record RecipeListItem(
    string Table,
    int Id,
    string Name,
    string Family,
    IReadOnlyList<int> Results,
    IReadOnlyList<RecipeIngredient> Ingredients,
    string Chance,
    long Fee,
    int Level,
    bool HasChanges,
    bool IsClone)
{
    public bool IsExternal { get; init; }

    public RecipeRef Ref => new(Table, Id);
}

public sealed record RecipeDiffEntry(string Table, int Id, string Field, string Original, string Changed);

public sealed record RecipeFilter
{
    public string? Query { get; init; }

    public string? Family { get; init; }

    public string? Table { get; init; }

    public int? MinLevel { get; init; }

    public int? MaxLevel { get; init; }

    public int? ItemId { get; init; }

    public bool ChangedOnly { get; init; }
}

public sealed record RecipeCloneResult(bool Done, RecipeRef Ref, CellIssueCode? Problem);

public enum RecipeBulkMode
{
    Percent,
    Add,
    Set,
}

public sealed record RecipeBulkResult(int Changed, int Skipped, IReadOnlyList<CellIssue> Issues);

public enum RecipeItemRole
{
    Result,
    Ingredient,
}

public sealed record RecipeUse(RecipeListItem Recipe, RecipeItemRole Role, int Count);

public sealed record RecipeList(string Table, string Family, IReadOnlyList<int> Ids);

public sealed record RecipeOffer(string Table, bool Added);

public sealed class RecipeEditorSession
{
    private const int UndoDepth = 200;

    private readonly TranslationOverrides _names;

    private readonly Dictionary<string, List<CellColumn>> _columns = new(StringComparer.Ordinal);

    private readonly Dictionary<string, SortedDictionary<int, IReadOnlyDictionary<string, string>>> _rows = new(StringComparer.Ordinal);

    private readonly Dictionary<string, ColumnObservation> _observed = new(StringComparer.Ordinal);

    private readonly List<(string Table, long From, long To)> _reserved;

    private readonly HashSet<RecipeRef> _external = [];

    private readonly Dictionary<string, RecipeList> _lists = new(StringComparer.Ordinal);

    private readonly List<OverridePack> _undo = [];

    private readonly List<OverridePack> _redo = [];

    private OverridePack _draft;

    private readonly StampCache<IReadOnlyList<RecipeListItem>> _all = new();

    private readonly StampCache<Dictionary<int, List<RecipeUse>>> _uses = new();

    public RecipeEditorSession(LibConfigXmlReader baseline, OverridePack? pack = null, IEnumerable<(string Table, long From, long To)>? reserved = null, LibConfigXmlReader? extended = null)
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
        foreach (var kind in RecipeNames.Kinds)
        {
            var table = kind.Table;
            var columns = raw.LoadTableFields(table).Select(field => new CellColumn(field.Name, field.DataType, field.IsKey)).ToList();
            if (columns.Count == 0)
            {
                continue;
            }

            _columns[table] = columns;
            var rows = new SortedDictionary<int, IReadOnlyDictionary<string, string>>();
            foreach (var row in raw.LoadRawRows(table))
            {
                if (row.TryGetValue(kind.KeyField, out var key) && int.TryParse(key.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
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
                    if (row.TryGetValue(kind.KeyField, out var key) && int.TryParse(key.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                    {
                        own.Add(id);
                    }
                }

                foreach (var id in rows.Keys.Where(id => !own.Contains(id)))
                {
                    _external.Add(new RecipeRef(table, id));
                }
            }
        }

        foreach (var list in raw.LoadCompounderLists())
        {
            _lists[list.Name] = new RecipeList(list.Name, RecipeNames.CompoundFamily, [.. list.Entries.Select(entry => entry.RecipeId)]);
        }

        var exchangeNames = raw.LoadAllNpcTalkTables().Select(talk => talk.ExchangeShopTable).Where(name => name.Length > 0).ToHashSet(StringComparer.Ordinal);
        foreach (var (name, ids) in raw.LoadExchangeLists(exchangeNames))
        {
            _lists[name] = new RecipeList(name, RecipeNames.ExchangeFamily, [.. ids]);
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
    }

    public Func<int, string>? ItemName { get; set; }

    public Func<int, bool>? ItemExists { get; set; }

    public OverridePack Pack => _draft;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public int ChangeCount => _draft.Cells.Count(cell => IsOurs(cell.Table)) + _draft.AddedRows.Count(row => IsOurs(row.Table));

    public int Count => _rows.Sum(pair => pair.Value.Count) + _draft.AddedRows.Count(row => RecipeNames.EditableTables.Contains(row.Table, StringComparer.Ordinal));

    public int ExternalCount => _external.Count;

    public IReadOnlyList<RecipeKind> Kinds => [.. RecipeNames.Kinds.Where(kind => _rows.ContainsKey(kind.Table))];

    public IReadOnlyList<string> Families => [.. RecipeNames.Families.Where(family => Kinds.Any(kind => kind.Family == family))];

    public bool OwnsTable(string table) => IsOurs(table);

    public IReadOnlyList<RecipeList> ListsFor(string family) =>
        [.. _lists.Values.Where(list => string.Equals(list.Family, family, StringComparison.Ordinal) && list.Ids.Count > 0).OrderBy(list => list.Table, StringComparer.Ordinal)];

    public static bool CanOffer(RecipeRef recipe) => RecipeNames.KindOf(recipe.Table) is { Family: RecipeNames.CompoundFamily or RecipeNames.ExchangeFamily };

    public IReadOnlyList<RecipeOffer> OffersOf(RecipeRef recipe)
    {
        var offers = new List<RecipeOffer>();
        if (!CanOffer(recipe))
        {
            return offers;
        }

        var family = RecipeNames.KindOf(recipe.Table)!.Family;
        foreach (var list in ListsFor(family))
        {
            if (_draft.IsAdded(list.Table, Key(recipe.Id)))
            {
                offers.Add(new RecipeOffer(list.Table, true));
            }
            else if (list.Ids.Contains(recipe.Id))
            {
                offers.Add(new RecipeOffer(list.Table, false));
            }
        }

        return offers;
    }

    public bool Offer(RecipeRef recipe, string listTable)
    {
        if (!CanOffer(recipe) || IsExternal(recipe) || Source(recipe) is null || !_lists.TryGetValue(listTable, out var list) || list.Ids.Count == 0)
        {
            return false;
        }

        if (!string.Equals(list.Family, RecipeNames.KindOf(recipe.Table)!.Family, StringComparison.Ordinal) || OffersOf(recipe).Any(offer => string.Equals(offer.Table, listTable, StringComparison.Ordinal)))
        {
            return false;
        }

        var before = _draft.Clone();
        _draft.AddRow(listTable, Key(recipe.Id), Key(list.Ids[0]));
        Remember(before);
        return true;
    }

    public bool Withdraw(RecipeRef recipe, string listTable)
    {
        if (!_lists.ContainsKey(listTable) || !_draft.IsAdded(listTable, Key(recipe.Id)))
        {
            return false;
        }

        var before = _draft.Clone();
        _draft.RemoveRow(listTable, Key(recipe.Id));
        Remember(before);
        return true;
    }

    public IReadOnlyList<CellColumn> Columns(string table) => _columns.TryGetValue(table, out var list) ? list : [];

    public CellColumn? Column(string table, string field) => Columns(table).FirstOrDefault(column => string.Equals(column.Name, field, StringComparison.Ordinal));

    public bool Exists(RecipeRef recipe) => Source(recipe) is not null;

    public bool IsClone(RecipeRef recipe) => _draft.IsAdded(recipe.Table, Key(recipe.Id));

    public bool IsExternal(RecipeRef recipe) => _external.Contains(recipe);

    public IReadOnlyList<RecipeListItem> Search(RecipeFilter? filter = null)
    {
        filter ??= new RecipeFilter();
        var terms = (filter.Query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var found = new List<RecipeListItem>();
        foreach (var item in All())
        {
            if (filter.Family is { } family && !string.Equals(item.Family, family, StringComparison.Ordinal)
                || filter.Table is { } table && !string.Equals(item.Table, table, StringComparison.Ordinal)
                || filter.MinLevel is { } low && item.Level < low
                || filter.MaxLevel is { } high && item.Level > high
                || filter.ChangedOnly && !item.HasChanges
                || filter.ItemId is { } wanted && !Touches(item, wanted)
                || !terms.All(term => Matches(item, term)))
            {
                continue;
            }

            found.Add(item);
        }

        return found;
    }

    public RecipeListItem? Find(RecipeRef recipe) => Describe(recipe);

    public IReadOnlyList<RecipeUse> Using(int itemId)
    {
        if (itemId <= 0)
        {
            return [];
        }

        var index = _uses.Get(_draft.Stamp, () =>
        {
            var built = new Dictionary<int, List<RecipeUse>>();
            void Add(int id, RecipeUse use)
            {
                if (!built.TryGetValue(id, out var list))
                {
                    list = [];
                    built[id] = list;
                }

                list.Add(use);
            }

            foreach (var item in All())
            {
                foreach (var result in item.Results.Distinct())
                {
                    Add(result, new RecipeUse(item, RecipeItemRole.Result, 1));
                }

                foreach (var slot in item.Ingredients)
                {
                    Add(slot.ItemId, new RecipeUse(item, RecipeItemRole.Ingredient, slot.Count));
                }
            }

            return built;
        });
        return index.TryGetValue(itemId, out var found) ? found : [];
    }

    public string Original(string table, int id, string field)
    {
        var kind = RecipeNames.KindOf(table);
        return Source(new RecipeRef(table, id)) is { } row && row.TryGetValue(field, out var value) ? (kind is not null && field == kind.KeyField ? Key(id) : value) : string.Empty;
    }

    public string Value(string table, int id, string field) =>
        _draft.TryGet(table, Key(id), field, out var changed) ? changed : Original(table, id, field);

    public string Name(RecipeRef recipe)
    {
        var field = NameFieldOf(recipe.Table);
        if (_draft.TryGet(recipe.Table, Key(recipe.Id), field, out var changed))
        {
            return changed.Trim();
        }

        return _names.Apply(recipe.Table, recipe.Id, field, Original(recipe.Table, recipe.Id, field)).Trim();
    }

    public bool IsChanged(string table, int id, string field) => _draft.Has(table, Key(id), field);

    public bool HasChanges(RecipeRef recipe) => IsClone(recipe) || _draft.TryGetRow(recipe.Table, Key(recipe.Id), out _);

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

    public RecipeBulkResult Bulk(IEnumerable<RecipeRef> recipes, string field, RecipeBulkMode mode, string amount)
    {
        ArgumentNullException.ThrowIfNull(recipes);
        var issues = new List<CellIssue>();
        var counts = string.Equals(field, RecipeNames.AllCounts, StringComparison.Ordinal);
        if (mode != RecipeBulkMode.Set && !CellValidator.TryNumber(amount, out _))
        {
            return new RecipeBulkResult(0, 0, [new CellIssue(CellIssueCode.NotANumber, true, amount ?? string.Empty)]);
        }

        if (counts && mode == RecipeBulkMode.Set && !CellValidator.TryNumber(amount, out _))
        {
            return new RecipeBulkResult(0, 0, [new CellIssue(CellIssueCode.NotANumber, true, amount ?? string.Empty)]);
        }

        var before = _draft.Clone();
        var changed = 0;
        var skipped = 0;
        foreach (var recipe in recipes.Distinct())
        {
            if (IsExternal(recipe) || Source(recipe) is null || RecipeNames.KindOf(recipe.Table) is not { } kind)
            {
                skipped++;
                continue;
            }

            List<string> targets = counts ? [.. kind.Ingredients.Where(slot => slot.CountField is not null && Number(recipe.Table, recipe.Id, slot.ItemField) != 0).Select(slot => slot.CountField!)] : [field];
            var touched = false;
            foreach (var target in targets)
            {
                var column = Column(recipe.Table, target);
                if (column is null || !column.Writable || mode != RecipeBulkMode.Set && !column.Editable)
                {
                    continue;
                }

                var text = NextText(recipe, column, mode, amount ?? string.Empty, counts);
                var result = Evaluate(recipe.Table, recipe.Id, target, text);
                if (result.Errors.Count > 0)
                {
                    issues.AddRange(result.Errors);
                    continue;
                }

                var current = Value(recipe.Table, recipe.Id, target);
                if (string.Equals(result.Value, current, StringComparison.Ordinal) || CellValidator.SameNumber(result.Value, current) && !column.IsText)
                {
                    touched = true;
                    continue;
                }

                Write(recipe.Table, recipe.Id, target, result.Value);
                changed++;
                touched = true;
            }

            if (!touched)
            {
                skipped++;
            }
        }

        if (changed > 0)
        {
            Remember(before);
        }

        return new RecipeBulkResult(changed, skipped, issues);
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

    public int RevertRecipe(RecipeRef recipe)
    {
        var key = Key(recipe.Id);
        return RevertWhere(cell => cell.Row == key && string.Equals(cell.Table, recipe.Table, StringComparison.Ordinal));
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

    public IReadOnlyList<RecipeDiffEntry> Diff(RecipeRef? recipe = null)
    {
        var entries = new List<RecipeDiffEntry>();
        foreach (var cell in _draft.Cells)
        {
            if (!IsOurs(cell.Table) || !int.TryParse(cell.Row, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) || recipe is { } wanted && (number != wanted.Id || !string.Equals(cell.Table, wanted.Table, StringComparison.Ordinal)))
            {
                continue;
            }

            entries.Add(new RecipeDiffEntry(cell.Table, number, cell.Field, Original(cell.Table, number, cell.Field), cell.Value));
        }

        return entries;
    }

    public bool IsFreeId(string table, int id)
    {
        var space = RecipeNames.SpaceOf(table);
        return space.Count > 0
            && id >= 1 && id <= RecipeNames.KindOf(table)!.KeyLimit
            && !space.Any(kind => _rows.TryGetValue(kind.Table, out var rows) && rows.ContainsKey(id))
            && !space.Any(kind => _draft.IsAdded(kind.Table, Key(id)))
            && !_reserved.Any(range => space.Any(kind => string.Equals(kind.Table, range.Table, StringComparison.Ordinal)) && id >= range.From && id <= range.To);
    }

    public int? NextFreeId(string table)
    {
        var space = RecipeNames.SpaceOf(table);
        if (RecipeNames.KindOf(table) is not { KeyIsItem: false } own)
        {
            return null;
        }

        var existing = _rows.TryGetValue(table, out var rows) ? rows.Keys.ToList() : new List<int>();
        var highest = existing.Concat(_draft.AddedIn(table).Select(row => int.TryParse(row.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0)).DefaultIfEmpty(0).Max();
        for (var id = Math.Max(highest + 1, 1); id <= own.KeyLimit; id++)
        {
            if (IsFreeId(table, id))
            {
                return id;
            }
        }

        for (var id = 1; id <= highest && space.Count > 0; id++)
        {
            if (IsFreeId(table, id))
            {
                return id;
            }
        }

        return null;
    }

    public RecipeCloneResult Clone(RecipeRef source, int? newId = null)
    {
        if (Describe(source) is null)
        {
            return new RecipeCloneResult(false, default, CellIssueCode.NoSuchCell);
        }

        if (IsExternal(source))
        {
            return new RecipeCloneResult(false, default, CellIssueCode.ReadOnlyRow);
        }

        var id = newId ?? NextFreeId(source.Table);
        if (id is not { } chosen)
        {
            return new RecipeCloneResult(false, default, CellIssueCode.OutOfRange);
        }

        var created = new RecipeRef(source.Table, chosen);
        if (!IsFreeId(source.Table, chosen))
        {
            return new RecipeCloneResult(false, created, CellIssueCode.OutOfRange);
        }

        if (RecipeNames.KindOf(source.Table)!.KeyIsItem && ItemExists is { } exists && !exists(chosen))
        {
            return new RecipeCloneResult(false, created, CellIssueCode.UnknownItem);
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

        var nameField = NameFieldOf(source.Table);
        if (!_draft.Has(source.Table, Key(chosen), nameField) && Column(source.Table, nameField) is not null)
        {
            _draft.SetOriginal(source.Table, Key(chosen), nameField, Original(source.Table, chosen, nameField));
            _draft.Set(source.Table, Key(chosen), nameField, shown);
        }

        Remember(before);
        return new RecipeCloneResult(true, created, null);
    }

    public bool DeleteClone(RecipeRef recipe)
    {
        if (!IsClone(recipe))
        {
            return false;
        }

        var before = _draft.Clone();
        _draft.RemoveRow(recipe.Table, Key(recipe.Id));
        foreach (var list in _lists.Values.Where(list => string.Equals(list.Family, RecipeNames.KindOf(recipe.Table)?.Family, StringComparison.Ordinal)))
        {
            _draft.RemoveRow(list.Table, Key(recipe.Id));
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

    private static string NameFieldOf(string table) => RecipeNames.KindOf(table)?.NameField ?? RecipeNames.NameField;

    private bool IsOurs(string table) => RecipeNames.EditableTables.Contains(table, StringComparer.Ordinal) || _lists.ContainsKey(table);

    private static string Observe(string table, string field) => table + "/" + field;

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static bool Touches(RecipeListItem item, int itemId) => item.Results.Contains(itemId) || item.Ingredients.Any(slot => slot.ItemId == itemId);

    private bool Matches(RecipeListItem item, string term)
    {
        if (item.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || item.Id.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.Ordinal))
        {
            return true;
        }

        if (ItemName is null)
        {
            return false;
        }

        return item.Results.Any(id => ItemName(id).Contains(term, StringComparison.OrdinalIgnoreCase)) || item.Ingredients.Any(slot => ItemName(slot.ItemId).Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    private IReadOnlyList<RecipeListItem> All() => _all.Get(_draft.Stamp, () => [.. Enumerate()]);

    private IEnumerable<RecipeListItem> Enumerate()
    {
        foreach (var kind in RecipeNames.Kinds)
        {
            if (!_rows.TryGetValue(kind.Table, out var rows))
            {
                continue;
            }

            foreach (var id in rows.Keys)
            {
                yield return Describe(new RecipeRef(kind.Table, id))!;
            }

            foreach (var added in _draft.AddedIn(kind.Table))
            {
                if (int.TryParse(added.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && Describe(new RecipeRef(kind.Table, id)) is { } item)
                {
                    yield return item;
                }
            }
        }
    }

    private RecipeListItem? Describe(RecipeRef recipe)
    {
        if (Source(recipe) is null || RecipeNames.KindOf(recipe.Table) is not { } kind)
        {
            return null;
        }

        var results = new List<int>();
        foreach (var field in kind.ResultFields)
        {
            if (Number(recipe.Table, recipe.Id, field) is var result and > 0)
            {
                results.Add(result);
            }
        }

        var slots = new List<RecipeIngredient>();
        foreach (var slot in kind.Ingredients)
        {
            if (Number(recipe.Table, recipe.Id, slot.ItemField) is var item and > 0)
            {
                slots.Add(new RecipeIngredient(item, slot.CountField is null ? 1 : Number(recipe.Table, recipe.Id, slot.CountField), slot.Position));
            }
        }

        var chance = kind.ChanceField is null ? string.Empty : Value(recipe.Table, recipe.Id, kind.ChanceField).Trim();
        var fee = kind.FeeField is null ? 0 : Long(recipe.Table, recipe.Id, kind.FeeField);
        var level = kind.LevelField is null ? 0 : Number(recipe.Table, recipe.Id, kind.LevelField);
        return new RecipeListItem(recipe.Table, recipe.Id, Name(recipe), kind.Family, results, slots, chance, fee, level, HasChanges(recipe), IsClone(recipe)) { IsExternal = IsExternal(recipe) };
    }

    private int Number(string table, int id, string field) =>
        int.TryParse(Value(table, id, field).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private long Long(string table, int id, string field) =>
        long.TryParse(Value(table, id, field).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private IReadOnlyDictionary<string, string>? Source(RecipeRef recipe)
    {
        if (!_rows.TryGetValue(recipe.Table, out var rows))
        {
            return null;
        }

        if (_draft.TryGetAdded(recipe.Table, Key(recipe.Id), out var like))
        {
            return int.TryParse(like, NumberStyles.Integer, CultureInfo.InvariantCulture, out var source) && rows.TryGetValue(source, out var found) ? found : null;
        }

        return rows.GetValueOrDefault(recipe.Id);
    }

    private string NextText(RecipeRef recipe, CellColumn column, RecipeBulkMode mode, string amount, bool counts)
    {
        if (mode == RecipeBulkMode.Set)
        {
            return amount;
        }

        CellValidator.TryNumber(Value(recipe.Table, recipe.Id, column.Name), out var current);
        CellValidator.TryNumber(amount, out var by);
        var next = mode == RecipeBulkMode.Percent ? current * (1 + by / 100d) : current + by;
        if (counts)
        {
            next = Math.Clamp(Math.Round(next, MidpointRounding.AwayFromZero), 1, RecipeNames.CountLimit);
        }

        return CellValidator.Format(column, next);
    }

    private CellSetResult Evaluate(string table, int id, string field, string text)
    {
        var recipe = new RecipeRef(table, id);
        var column = Column(table, field);
        if (IsExternal(recipe))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.ReadOnlyRow, true, table + "/" + Key(id))]);
        }

        if (!IsOurs(table) || column is null || Source(recipe) is not { } row || !row.ContainsKey(field))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.NoSuchCell, true, table + "/" + Key(id) + "/" + field)]);
        }

        var result = CellValidator.EvaluateField(column, text, _observed.GetValueOrDefault(Observe(table, field)));
        if (result.Errors.Count > 0 || !column.Editable || RecipeNames.KindOf(table) is not { } kind)
        {
            return result;
        }

        CellValidator.TryNumber(result.Value, out var number);
        var issues = result.Issues.ToList();
        if (kind.ItemFields.Contains(field, StringComparer.Ordinal))
        {
            issues.RemoveAll(issue => issue.Code is CellIssueCode.BelowBaseline or CellIssueCode.AboveBaseline);
        }

        if (RecipeNames.LimitOf(kind, field) is { } limit && (number < limit.Min || number > limit.Max))
        {
            issues.Add(new CellIssue(CellIssueCode.OutOfRange, true, limit.Min.ToString(CultureInfo.InvariantCulture) + ".." + limit.Max.ToString(CultureInfo.InvariantCulture)));
            return result with { Issues = issues };
        }

        if (kind.ItemFields.Contains(field, StringComparer.Ordinal) && number > 0 && ItemExists is { } exists && !exists((int)number))
        {
            issues.Add(new CellIssue(CellIssueCode.UnknownItem, false, result.Value));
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
