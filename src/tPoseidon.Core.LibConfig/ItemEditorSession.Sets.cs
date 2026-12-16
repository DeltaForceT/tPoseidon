using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public readonly record struct SetRef(string Table, int Id);

public sealed record SetListItem(
    string Table,
    int Id,
    string Name,
    IReadOnlyList<int> Members,
    IReadOnlyList<EquipSetBonus> Bonuses,
    string Effect,
    bool HasChanges,
    bool IsClone,
    bool IsExternal)
{
    public SetRef Ref => new(Table, Id);

    public bool HasBonuses => string.Equals(Table, ItemNames.SetTable, StringComparison.Ordinal);
}

public sealed record SetFilter
{
    public string? Query { get; init; }

    public string? Table { get; init; }

    public int? ItemId { get; init; }

    public bool ChangedOnly { get; init; }
}

public sealed record SetCloneResult(bool Done, SetRef Ref, CellIssueCode? Problem);

public sealed record SetMemberResult(bool Stored, IReadOnlyList<CellIssue> Issues);

public sealed partial class ItemEditorSession
{
    public const int SetNameLimit = 31;

    public const int SetIdLimit = 65535;

    public const int SetBonusMin = short.MinValue;

    public const int SetBonusMax = short.MaxValue;

    public const string SetEffectField = "SetEffect";

    public static IReadOnlyList<string> SetTables { get; } = [SetTable, FashionSetTable];

    public Func<int, bool>? SetItemExists { get; set; }

    public int SetCount => SetTables.Sum(table => _rows.TryGetValue(table, out var rows) ? rows.Count : 0) + _draft.AddedRows.Count(row => SetTables.Contains(row.Table, StringComparer.Ordinal));

    public IReadOnlyList<string> SetMemberFieldsOf(string table) =>
        [.. Columns(table).Where(column => IsMemberColumn(column.Name)).OrderBy(column => MemberSlot(column.Name)).Select(column => column.Name)];

    public IReadOnlyList<string> SetBonusFieldsOf(string table) =>
        string.Equals(table, SetTable, StringComparison.Ordinal) ? SetBonusFields : [];

    public bool SetExists(SetRef set) => Source(set.Table, set.Id) is not null && SetTables.Contains(set.Table, StringComparer.Ordinal);

    public bool IsSetClone(SetRef set) => _draft.IsAdded(set.Table, Key(set.Id));

    public bool IsSetExternal(SetRef set) => _external.Contains((set.Table, set.Id));

    public bool SetHasChanges(SetRef set) => _draft.TryGetRow(set.Table, Key(set.Id), out _) || IsSetClone(set) || MemberItemEdits(set);

    public string SetName(SetRef set) => Name(set.Table, set.Id);

    public IReadOnlyList<int> MembersOf(SetRef set) =>
        [.. SetMemberFieldsOf(set.Table).Select(field => (int)Wide(Value(set.Table, set.Id, field))).Where(member => member > 0).Distinct()];

    public SetListItem? FindSet(SetRef set) => DescribeSet(set);

    public IReadOnlyList<SetListItem> SearchSets(SetFilter? filter = null)
    {
        filter ??= new SetFilter();
        var terms = (filter.Query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var found = new List<SetListItem>();
        foreach (var table in SetTables)
        {
            if (filter.Table is { } only && !string.Equals(only, table, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var set in AllSetRefs(table))
            {
                if (DescribeSet(set) is not { } item
                    || filter.ChangedOnly && !item.HasChanges
                    || filter.ItemId is { } wanted && !item.Members.Contains(wanted)
                    || !terms.All(term => item.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || item.Id.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.Ordinal) || item.Members.Any(member => MemberName(member).Contains(term, StringComparison.OrdinalIgnoreCase))))
                {
                    continue;
                }

                found.Add(item);
            }
        }

        return found;
    }

    public SetMemberResult ReplaceMembers(SetRef set, IReadOnlyList<int> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        if (IsSetExternal(set))
        {
            return new SetMemberResult(false, [new CellIssue(CellIssueCode.ReadOnlyRow, true, set.Table + "/" + Key(set.Id))]);
        }

        var fields = SetMemberFieldsOf(set.Table);
        if (!SetExists(set) || fields.Count == 0)
        {
            return new SetMemberResult(false, [new CellIssue(CellIssueCode.NoSuchCell, true, set.Table + "/" + Key(set.Id))]);
        }

        var wanted = members.Where(member => member > 0).Distinct().ToList();
        if (wanted.Count > fields.Count)
        {
            return new SetMemberResult(false, [new CellIssue(CellIssueCode.OutOfRange, true, "0.." + fields.Count.ToString(CultureInfo.InvariantCulture))]);
        }

        var issues = new List<CellIssue>();
        foreach (var member in wanted)
        {
            if (member > int.MaxValue / 2)
            {
                return new SetMemberResult(false, [new CellIssue(CellIssueCode.OutOfRange, true, Key(member))]);
            }

            if (!MemberKnown(member))
            {
                issues.Add(new CellIssue(CellIssueCode.UnknownItem, false, Key(member)));
            }
        }

        var before = _draft.Clone();
        var previous = MembersOf(set);
        for (var slot = 0; slot < fields.Count; slot++)
        {
            Write(set.Table, set.Id, fields[slot], Key(slot < wanted.Count ? wanted[slot] : 0));
        }

        if (string.Equals(set.Table, SetTable, StringComparison.Ordinal) && Column(ItemNames.Tables[0], EquipmentFields.SetField) is not null)
        {
            foreach (var removed in previous.Except(wanted))
            {
                LinkMember(removed, set.Id, linked: false);
            }

            foreach (var added in wanted)
            {
                LinkMember(added, set.Id, linked: true);
            }
        }

        Remember(before);
        return new SetMemberResult(true, issues);
    }

    public SetMemberResult AddMember(SetRef set, int itemId)
    {
        var members = MembersOf(set).ToList();
        if (itemId <= 0)
        {
            return new SetMemberResult(false, [new CellIssue(CellIssueCode.OutOfRange, true, Key(itemId))]);
        }

        if (members.Contains(itemId))
        {
            return new SetMemberResult(false, [new CellIssue(CellIssueCode.OutOfRange, true, Key(itemId))]);
        }

        members.Add(itemId);
        return ReplaceMembers(set, members);
    }

    public SetMemberResult RemoveMember(SetRef set, int itemId)
    {
        var members = MembersOf(set).ToList();
        if (!members.Remove(itemId))
        {
            return new SetMemberResult(false, [new CellIssue(CellIssueCode.NoSuchCell, true, Key(itemId))]);
        }

        return ReplaceMembers(set, members);
    }

    public SetMemberResult ReplaceMember(SetRef set, int oldItem, int newItem)
    {
        var members = MembersOf(set).ToList();
        var at = members.IndexOf(oldItem);
        if (at < 0 || newItem <= 0 || members.Contains(newItem))
        {
            return new SetMemberResult(false, [new CellIssue(CellIssueCode.OutOfRange, true, Key(newItem))]);
        }

        members[at] = newItem;
        return ReplaceMembers(set, members);
    }

    public CellSetResult SetSetField(SetRef set, string field, string text)
    {
        if (!SetExists(set))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.NoSuchCell, true, set.Table + "/" + Key(set.Id) + "/" + field)]);
        }

        if (IsMemberColumn(field))
        {
            var parsed = CellValidator.TryNumber(text, out var number) && number >= 0 && number == Math.Floor(number);
            if (!parsed)
            {
                return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.NotANumber, true, text ?? string.Empty)]);
            }

            var slots = SetMemberFieldsOf(set.Table);
            var current = slots.Select(slot => (int)Wide(Value(set.Table, set.Id, slot))).ToList();
            var at = slots.ToList().IndexOf(field);
            if (at < 0)
            {
                return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.NoSuchCell, true, field)]);
            }

            current[at] = (int)number;
            var result = ReplaceMembers(set, current);
            return new CellSetResult(result.Stored, Key((int)number), result.Issues) { };
        }

        var evaluated = Evaluate(set.Table, set.Id, field, text);
        if (evaluated.Errors.Count > 0)
        {
            return evaluated;
        }

        if (string.Equals(field, NameField, StringComparison.Ordinal) && evaluated.Value.Trim().Length > SetNameLimit)
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.TooLong, true, SetNameLimit.ToString(CultureInfo.InvariantCulture))]);
        }

        if (BonusOutOfRange(set.Table, field, evaluated.Value))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.OutOfRange, true, SetBonusMin.ToString(CultureInfo.InvariantCulture) + ".." + SetBonusMax.ToString(CultureInfo.InvariantCulture))]);
        }

        return Set(set.Table, set.Id, field, text);
    }

    private bool BonusOutOfRange(string table, string field, string value) =>
        string.Equals(table, SetTable, StringComparison.Ordinal) && SetBonusFields.Contains(field, StringComparer.Ordinal) && CellValidator.TryNumber(value, out var number) && (number < SetBonusMin || number > SetBonusMax);

    public bool IsSetFreeId(string table, int id) =>
        SetTables.Contains(table, StringComparer.Ordinal) && id is >= 1 and <= SetIdLimit && _rows.TryGetValue(table, out var rows) && !rows.ContainsKey(id) && !_draft.IsAdded(table, Key(id));

    public int? NextFreeSetId(string table)
    {
        if (!_rows.TryGetValue(table, out var rows))
        {
            return null;
        }

        var highest = rows.Keys.Concat(_draft.AddedIn(table).Select(row => int.TryParse(row.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0)).DefaultIfEmpty(0).Max();
        for (var id = highest + 1; id <= SetIdLimit; id++)
        {
            if (IsSetFreeId(table, id))
            {
                return id;
            }
        }

        for (var id = 1; id <= highest; id++)
        {
            if (IsSetFreeId(table, id))
            {
                return id;
            }
        }

        return null;
    }

    public SetCloneResult CloneSet(SetRef source, int? newId = null)
    {
        if (!SetExists(source))
        {
            return new SetCloneResult(false, default, CellIssueCode.NoSuchCell);
        }

        if (IsSetExternal(source))
        {
            return new SetCloneResult(false, default, CellIssueCode.ReadOnlyRow);
        }

        var id = newId ?? NextFreeSetId(source.Table);
        if (id is not { } chosen)
        {
            return new SetCloneResult(false, default, CellIssueCode.OutOfRange);
        }

        var created = new SetRef(source.Table, chosen);
        if (!IsSetFreeId(source.Table, chosen))
        {
            return new SetCloneResult(false, created, CellIssueCode.OutOfRange);
        }

        var before = _draft.Clone();
        var shown = SetName(source);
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

        if (!_draft.Has(source.Table, Key(chosen), NameField) && Column(source.Table, NameField) is not null)
        {
            _draft.SetOriginal(source.Table, Key(chosen), NameField, Original(source.Table, chosen, NameField));
            _draft.Set(source.Table, Key(chosen), NameField, shown.Length > SetNameLimit ? shown[..SetNameLimit] : shown);
        }

        Remember(before);
        return new SetCloneResult(true, created, null);
    }

    public bool DeleteSetClone(SetRef set)
    {
        if (!IsSetClone(set))
        {
            return false;
        }

        var before = _draft.Clone();
        _draft.RemoveRow(set.Table, Key(set.Id));
        Remember(before);
        return true;
    }

    public int RevertSet(SetRef set)
    {
        var key = Key(set.Id);
        var itemKeys = MemberItemRows(set).ToList();
        var before = _draft.Clone();
        var reverted = RevertWhere(cell => cell.Row == key && string.Equals(cell.Table, set.Table, StringComparison.Ordinal) || cell.Field == EquipmentFields.SetField && itemKeys.Contains((cell.Table, cell.Row)), remember: false);
        if (reverted > 0)
        {
            Remember(before);
        }

        return reverted;
    }

    public BulkResult BulkSets(IEnumerable<SetRef> sets, string field, BulkMode mode, string amount)
    {
        ArgumentNullException.ThrowIfNull(sets);
        var issues = new List<CellIssue>();
        if (mode != BulkMode.Set && !CellValidator.TryNumber(amount, out _))
        {
            return new BulkResult(0, 0, [new CellIssue(CellIssueCode.NotANumber, true, amount ?? string.Empty)]);
        }

        var before = _draft.Clone();
        var changed = 0;
        var skipped = 0;
        foreach (var set in sets.Distinct())
        {
            var column = Column(set.Table, field);
            if (IsSetExternal(set) || !SetExists(set) || column is null || !column.Writable || IsMemberColumn(field) || mode != BulkMode.Set && !column.Editable)
            {
                skipped++;
                continue;
            }

            string text;
            if (mode == BulkMode.Set)
            {
                text = amount ?? string.Empty;
            }
            else
            {
                CellValidator.TryNumber(Value(set.Table, set.Id, field), out var current);
                CellValidator.TryNumber(amount, out var by);
                text = CellValidator.Format(column, mode == BulkMode.Percent ? current * (1 + by / 100d) : current + by);
            }

            var result = Evaluate(set.Table, set.Id, field, text);
            if (result.Errors.Count > 0 || BonusOutOfRange(set.Table, field, result.Value))
            {
                issues.AddRange(result.Errors.Count > 0 ? result.Errors : [new CellIssue(CellIssueCode.OutOfRange, true, SetBonusMin.ToString(CultureInfo.InvariantCulture) + ".." + SetBonusMax.ToString(CultureInfo.InvariantCulture))]);
                skipped++;
                continue;
            }

            var existing = Value(set.Table, set.Id, field);
            if (string.Equals(result.Value, existing, StringComparison.Ordinal) || CellValidator.SameNumber(result.Value, existing) && !column.IsText)
            {
                skipped++;
                continue;
            }

            Write(set.Table, set.Id, field, result.Value);
            changed++;
        }

        if (changed > 0)
        {
            Remember(before);
        }

        return new BulkResult(changed, skipped, issues);
    }

    public IReadOnlyList<string> BulkSetFields(IEnumerable<SetRef> sets) =>
        [.. sets.Select(set => set.Table).Distinct(StringComparer.Ordinal).SelectMany(table => Columns(table).Where(column => column.Editable && !column.IsKey && !IsMemberColumn(column.Name)).Select(column => column.Name)).Distinct(StringComparer.Ordinal)];

    public Func<int, string> MemberLabel { get; set; } = id => "#" + id.ToString(CultureInfo.InvariantCulture);

    private string MemberName(int id) => FindAny(id)?.Name ?? MemberLabel(id);

    private bool MemberKnown(int id) => SetItemExists?.Invoke(id) ?? FindAny(id) is not null;

    private IEnumerable<SetRef> AllSetRefs(string table)
    {
        if (!_rows.TryGetValue(table, out var rows))
        {
            yield break;
        }

        foreach (var id in rows.Keys)
        {
            yield return new SetRef(table, id);
        }

        foreach (var added in _draft.AddedIn(table))
        {
            if (int.TryParse(added.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
            {
                yield return new SetRef(table, id);
            }
        }
    }

    private SetListItem? DescribeSet(SetRef set)
    {
        if (!SetExists(set))
        {
            return null;
        }

        var bonuses = string.Equals(set.Table, SetTable, StringComparison.Ordinal) ? SetBonuses(set.Id) : [];
        var effect = Column(set.Table, SetEffectField) is null ? string.Empty : Value(set.Table, set.Id, SetEffectField).Trim();
        return new SetListItem(set.Table, set.Id, SetName(set), MembersOf(set), bonuses, effect, SetHasChanges(set), IsSetClone(set), IsSetExternal(set));
    }

    private IEnumerable<(string Table, string Row)> MemberItemRows(SetRef set)
    {
        foreach (var member in MembersOf(set))
        {
            foreach (var table in ItemNames.Tables)
            {
                if (_rows.TryGetValue(table, out var rows) && rows.ContainsKey(member))
                {
                    yield return (table, Key(member));
                }
            }
        }
    }

    private bool MemberItemEdits(SetRef set) =>
        string.Equals(set.Table, SetTable, StringComparison.Ordinal) && MemberItemRows(set).Any(item => _draft.Has(item.Table, item.Row, EquipmentFields.SetField));

    private void LinkMember(int itemId, int setId, bool linked)
    {
        foreach (var table in ItemNames.Tables)
        {
            if (!_rows.TryGetValue(table, out var rows) || !rows.ContainsKey(itemId) && !_draft.IsAdded(table, Key(itemId)) || Column(table, EquipmentFields.SetField) is null || IsExternal(table, itemId))
            {
                continue;
            }

            var current = (int)Wide(Value(table, itemId, EquipmentFields.SetField));
            if (linked)
            {
                Write(table, itemId, EquipmentFields.SetField, Key(setId));
            }
            else if (current == setId)
            {
                Write(table, itemId, EquipmentFields.SetField, "0");
            }
        }
    }
}
