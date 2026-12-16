using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public sealed record GiftSlot(int Slot, int ItemId, int Count);

public sealed record GiftListItem(
    int Id,
    int Level,
    int Mask,
    string Sender,
    string Title,
    string Message,
    IReadOnlyList<GiftSlot> Items,
    bool HasChanges,
    bool IsClone)
{
    public bool IsExternal { get; init; }
}

public sealed record GiftFilter
{
    public string? Query { get; init; }

    public int? Job { get; init; }

    public int? MinLevel { get; init; }

    public int? MaxLevel { get; init; }

    public int? ItemId { get; init; }

    public bool ChangedOnly { get; init; }
}

public sealed record GiftUse(GiftListItem Gift, int Count);

public sealed partial class BoxEditorSession
{
    private readonly Dictionary<int, string> _species = [];

    public string SpeciesName(int species) => _species.GetValueOrDefault(species, string.Empty);

    public int GiftSlotCount
    {
        get
        {
            var slots = Columns(BoxNames.GiftTable).Count(column => BoxNames.Family(column.Name) == "ItemId");
            return slots > 0 ? slots : 8;
        }
    }

    public int GiftCount => GiftIds().Count;

    public bool HasGift(int id) => Source(BoxNames.GiftTable, id) is not null;

    public bool IsGiftClone(int id) => _draft.IsAdded(BoxNames.GiftTable, Key(id));

    public bool IsGiftExternal(int id) => IsRowExternal(BoxNames.GiftTable, id);

    public bool GiftHasChanges(int id) => IsGiftClone(id) || _draft.TryGetRow(BoxNames.GiftTable, Key(id), out _);

    public int GiftChangeCount => _draft.Cells.Count(cell => cell.Table == BoxNames.GiftTable) + _draft.AddedRows.Count(row => row.Table == BoxNames.GiftTable);

    public int GiftMask(int id) => BoxNames.ParseMask(Value(BoxNames.GiftTable, id, BoxNames.GiftJobsField));

    public int GiftLevel(int id) => Number(BoxNames.GiftTable, id, BoxNames.GiftLevelField);

    public IReadOnlyList<GiftSlot> GiftItems(int id)
    {
        var items = new List<GiftSlot>();
        if (!HasGift(id))
        {
            return items;
        }

        for (var slot = 0; slot < GiftSlotCount; slot++)
        {
            var item = Number(BoxNames.GiftTable, id, BoxNames.GiftItemField(slot));
            if (item > 0)
            {
                items.Add(new GiftSlot(slot, item, Number(BoxNames.GiftTable, id, BoxNames.GiftCountField(slot))));
            }
        }

        return items;
    }

    public GiftListItem? Gift(int id)
    {
        if (!HasGift(id))
        {
            return null;
        }

        return new GiftListItem(
            id,
            GiftLevel(id),
            GiftMask(id),
            Value(BoxNames.GiftTable, id, BoxNames.GiftSenderField).Trim(),
            Value(BoxNames.GiftTable, id, BoxNames.GiftTitleField).Trim(),
            Value(BoxNames.GiftTable, id, BoxNames.GiftMessageField).Trim(),
            GiftItems(id),
            GiftHasChanges(id),
            IsGiftClone(id))
        {
            IsExternal = IsGiftExternal(id),
        };
    }

    public IReadOnlyList<GiftListItem> SearchGifts(GiftFilter? filter = null)
    {
        filter ??= new GiftFilter();
        var terms = (filter.Query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var found = new List<GiftListItem>();
        foreach (var id in GiftIds())
        {
            if (Gift(id) is not { } gift
                || filter.Job is { } job && (job is < 1 or > BoxNames.GiftJobTypes || (gift.Mask & (1 << (job - 1))) == 0)
                || filter.MinLevel is { } min && gift.Level < min
                || filter.MaxLevel is { } max && gift.Level > max
                || filter.ItemId is { } wanted && gift.Items.All(slot => slot.ItemId != wanted)
                || filter.ChangedOnly && !gift.HasChanges
                || !terms.All(term => GiftMatches(gift, term)))
            {
                continue;
            }

            found.Add(gift);
        }

        return [.. found.OrderBy(gift => gift.Level).ThenBy(gift => gift.Id)];
    }

    public IReadOnlyList<GiftUse> GiftUsing(int itemId)
    {
        var uses = new List<GiftUse>();
        if (itemId <= 0)
        {
            return uses;
        }

        foreach (var gift in SearchGifts())
        {
            foreach (var slot in gift.Items.Where(slot => slot.ItemId == itemId))
            {
                uses.Add(new GiftUse(gift, slot.Count));
            }
        }

        return uses;
    }

    public CellSetResult SetGiftMask(int id, int mask)
    {
        if (mask == 0)
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.NotAFlag, true, string.Empty)]);
        }

        return Set(BoxNames.GiftTable, id, BoxNames.GiftJobsField, BoxNames.MaskText(mask));
    }

    public CellSetResult SetGiftJob(int id, int type, bool on)
    {
        var mask = GiftMask(id);
        var bit = 1 << (type - 1);
        return SetGiftMask(id, on ? mask | bit : mask & ~bit);
    }

    public BoxEntryResult AddGiftItem(int id, int itemId, int count)
    {
        if (!HasGift(id))
        {
            return new BoxEntryResult(false, -1, CellIssueCode.NoSuchCell);
        }

        if (IsGiftExternal(id))
        {
            return new BoxEntryResult(false, -1, CellIssueCode.ReadOnlyRow);
        }

        var slot = Enumerable.Range(0, GiftSlotCount).FirstOrDefault(index => Number(BoxNames.GiftTable, id, BoxNames.GiftItemField(index)) <= 0, -1);
        if (slot < 0 || itemId <= 0 || count is < 1 or > BoxNames.GiftCountLimit)
        {
            return new BoxEntryResult(false, -1, CellIssueCode.OutOfRange);
        }

        var before = _draft.Clone();
        WriteGiftSlot(id, slot, itemId, count);
        Remember(before);
        return new BoxEntryResult(true, slot, null);
    }

    public CellSetResult SetGiftItem(int id, int slot, int itemId)
    {
        if (itemId <= 0)
        {
            var removed = RemoveGiftItem(id, slot);
            return new CellSetResult(removed, "0", removed ? [] : [new CellIssue(CellIssueCode.NoSuchCell, true, BoxNames.GiftItemField(slot))]);
        }

        var result = Evaluate(BoxNames.GiftTable, id, BoxNames.GiftItemField(slot), itemId.ToString(CultureInfo.InvariantCulture));
        if (result.Errors.Count > 0)
        {
            return result;
        }

        var before = _draft.Clone();
        var count = Number(BoxNames.GiftTable, id, BoxNames.GiftCountField(slot));
        WriteGiftSlot(id, slot, itemId, count > 0 ? count : 1);
        Remember(before);
        return result with { Stored = true };
    }

    public bool RemoveGiftItem(int id, int slot)
    {
        if (!HasGift(id) || IsGiftExternal(id) || GiftItems(id).All(item => item.Slot != slot))
        {
            return false;
        }

        var kept = GiftItems(id).Where(item => item.Slot != slot).ToList();
        var before = _draft.Clone();
        for (var index = 0; index < GiftSlotCount; index++)
        {
            if (index < kept.Count)
            {
                WriteGiftSlot(id, index, kept[index].ItemId, kept[index].Count);
            }
            else
            {
                ClearGiftSlot(id, index);
            }
        }

        Remember(before);
        return true;
    }

    public BoxBulkResult GiftBulk(IEnumerable<int> gifts, string field, BoxBulkMode mode, string amount)
    {
        ArgumentNullException.ThrowIfNull(gifts);
        if (!CellValidator.TryNumber(amount, out var by))
        {
            return new BoxBulkResult(0, 0, [new CellIssue(CellIssueCode.NotANumber, true, amount ?? string.Empty)]);
        }

        var counts = string.Equals(field, BoxNames.GiftAllCounts, StringComparison.Ordinal);
        var levels = string.Equals(field, BoxNames.GiftLevelField, StringComparison.Ordinal);
        if (!counts && !levels)
        {
            return new BoxBulkResult(0, 0, []);
        }

        var before = _draft.Clone();
        var changed = 0;
        var skipped = 0;
        foreach (var id in gifts.Distinct())
        {
            if (!HasGift(id) || IsGiftExternal(id))
            {
                skipped++;
                continue;
            }

            var touched = 0;
            if (levels)
            {
                touched += Rescale(id, BoxNames.GiftLevelField, mode, by, 1, BoxNames.GiftLevelLimit, 0, BoxNames.GiftTable) ? 1 : 0;
            }
            else
            {
                foreach (var slot in GiftItems(id))
                {
                    touched += Rescale(id, BoxNames.GiftCountField(slot.Slot), mode, by, 1, BoxNames.GiftCountLimit, 1, BoxNames.GiftTable) ? 1 : 0;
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

    public int RevertGift(int id)
    {
        var key = Key(id);
        return RevertWhere(cell => cell.Table == BoxNames.GiftTable && cell.Row == key);
    }

    public int RevertAllGifts() => RevertWhere(cell => cell.Table == BoxNames.GiftTable);

    public bool IsFreeGiftId(int id) =>
        id >= 1 && !(_rows.TryGetValue(BoxNames.GiftTable, out var rows) && rows.ContainsKey(id)) && !_draft.IsAdded(BoxNames.GiftTable, Key(id));

    public int? NextFreeGiftId()
    {
        var highest = GiftIds().DefaultIfEmpty(0).Max();
        for (var id = highest + 1; id < int.MaxValue; id++)
        {
            if (IsFreeGiftId(id))
            {
                return id;
            }
        }

        return null;
    }

    public BoxCloneResult CloneGift(int source, int? newId = null)
    {
        if (!HasGift(source))
        {
            return new BoxCloneResult(false, 0, CellIssueCode.NoSuchCell);
        }

        if (IsGiftExternal(source))
        {
            return new BoxCloneResult(false, 0, CellIssueCode.ReadOnlyRow);
        }

        var id = newId ?? NextFreeGiftId();
        if (id is not { } chosen || !IsFreeGiftId(chosen))
        {
            return new BoxCloneResult(false, newId ?? 0, CellIssueCode.OutOfRange);
        }

        var before = _draft.Clone();
        CopyGiftRow(source, chosen);
        Remember(before);
        return new BoxCloneResult(true, chosen, null);
    }

    public BoxCloneResult NewGift(int level, int? like = null)
    {
        if (level is < 1 or > BoxNames.GiftLevelLimit)
        {
            return new BoxCloneResult(false, 0, CellIssueCode.OutOfRange);
        }

        var template = like is { } wanted && HasGift(wanted) && !IsGiftExternal(wanted)
            ? wanted
            : GiftIds().FirstOrDefault(id => !IsGiftExternal(id), -1);
        if (template < 0)
        {
            return new BoxCloneResult(false, 0, CellIssueCode.NoSuchCell);
        }

        var id = NextFreeGiftId();
        if (id is not { } chosen)
        {
            return new BoxCloneResult(false, 0, CellIssueCode.OutOfRange);
        }

        var before = _draft.Clone();
        CopyGiftRow(template, chosen);
        Write(BoxNames.GiftTable, chosen, BoxNames.GiftLevelField, Key(level));
        Write(BoxNames.GiftTable, chosen, BoxNames.GiftJobsField, BoxNames.MaskText((1 << BoxNames.GiftJobTypes) - 1));
        for (var slot = 0; slot < GiftSlotCount; slot++)
        {
            ClearGiftSlot(chosen, slot);
        }

        Remember(before);
        return new BoxCloneResult(true, chosen, null);
    }

    public bool DeleteGift(int id)
    {
        if (!IsGiftClone(id))
        {
            return false;
        }

        var before = _draft.Clone();
        _draft.RemoveRow(BoxNames.GiftTable, Key(id));
        Remember(before);
        return true;
    }

    private void LoadSpecies(LibConfigXmlReader raw)
    {
        foreach (var row in raw.LoadRawRows(BoxNames.SpeciesTable))
        {
            if (row.TryGetValue("ChrType", out var number) && int.TryParse(number.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var species) && row.TryGetValue("Name", out var name) && name.Trim().Length > 0)
            {
                _species.TryAdd(species, name.Trim());
            }
        }
    }

    private SortedSet<int> GiftIds()
    {
        var ids = new SortedSet<int>();
        if (_rows.TryGetValue(BoxNames.GiftTable, out var rows))
        {
            ids.UnionWith(rows.Keys);
        }

        foreach (var added in _draft.AddedIn(BoxNames.GiftTable))
        {
            if (int.TryParse(added.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && Source(BoxNames.GiftTable, id) is not null)
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    private bool GiftMatches(GiftListItem gift, string term)
    {
        if (gift.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
            || gift.Sender.Contains(term, StringComparison.OrdinalIgnoreCase)
            || gift.Message.Contains(term, StringComparison.OrdinalIgnoreCase)
            || gift.Id.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.Ordinal)
            || gift.Level.ToString(CultureInfo.InvariantCulture) == term)
        {
            return true;
        }

        return gift.Items.Any(slot => slot.ItemId.ToString(CultureInfo.InvariantCulture) == term || ItemName is not null && ItemName(slot.ItemId).Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    private void CopyGiftRow(int source, int chosen)
    {
        var like = _draft.TryGetAdded(BoxNames.GiftTable, Key(source), out var origin) ? origin : Key(source);
        _draft.AddRow(BoxNames.GiftTable, Key(chosen), like);
        if (_draft.TryGetRow(BoxNames.GiftTable, Key(source), out var edits))
        {
            foreach (var (field, value) in edits)
            {
                _draft.SetOriginal(BoxNames.GiftTable, Key(chosen), field, Original(BoxNames.GiftTable, chosen, field));
                _draft.Set(BoxNames.GiftTable, Key(chosen), field, value);
            }
        }
    }

    private void WriteGiftSlot(int id, int slot, int itemId, int count)
    {
        Write(BoxNames.GiftTable, id, BoxNames.GiftItemField(slot), Key(itemId));
        Write(BoxNames.GiftTable, id, BoxNames.GiftCountField(slot), Key(count));
        if (Source(BoxNames.GiftTable, id)?.ContainsKey(BoxNames.GiftNameField(slot)) == true)
        {
            var name = ItemName?.Invoke(itemId) ?? string.Empty;
            Write(BoxNames.GiftTable, id, BoxNames.GiftNameField(slot), name.Length > 0 && !name.StartsWith('#') ? name : " ");
        }
    }

    private void ClearGiftSlot(int id, int slot)
    {
        Write(BoxNames.GiftTable, id, BoxNames.GiftItemField(slot), "0");
        Write(BoxNames.GiftTable, id, BoxNames.GiftCountField(slot), "0");
        if (Source(BoxNames.GiftTable, id)?.ContainsKey(BoxNames.GiftNameField(slot)) == true)
        {
            Write(BoxNames.GiftTable, id, BoxNames.GiftNameField(slot), " ");
        }
    }

    private CellSetResult EvaluateGift(int id, string field, string text)
    {
        if (IsRowExternal(BoxNames.GiftTable, id))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.ReadOnlyRow, true, BoxNames.GiftTable + "/" + Key(id))]);
        }

        var column = Column(BoxNames.GiftTable, field);
        if (column is null || Source(BoxNames.GiftTable, id) is not { } row || !row.ContainsKey(field))
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.NoSuchCell, true, BoxNames.GiftTable + "/" + Key(id) + "/" + field)]);
        }

        var result = CellValidator.EvaluateField(column, text, null);
        if (result.Errors.Count > 0)
        {
            return result;
        }

        if (field == BoxNames.GiftJobsField)
        {
            var mask = BoxNames.ParseMask(result.Value);
            var valid = mask != 0 && mask > 0 && mask < 1 << BoxNames.GiftJobTypes;
            return valid
                ? new CellSetResult(false, BoxNames.MaskText(mask), [])
                : result with { Issues = [new CellIssue(CellIssueCode.NotAFlag, true, result.Value)] };
        }

        if (column.IsText)
        {
            var limit = field switch
            {
                BoxNames.GiftSenderField => BoxNames.GiftSenderLimit,
                BoxNames.GiftTitleField => BoxNames.GiftTitleLimit,
                BoxNames.GiftMessageField => BoxNames.GiftMessageLimit,
                _ => int.MaxValue,
            };
            return result.Value.Length > limit
                ? result with { Issues = [new CellIssue(CellIssueCode.TooLong, true, limit.ToString(CultureInfo.InvariantCulture))] }
                : result with { Issues = [] };
        }

        var issues = result.Issues.Where(issue => issue.Code is not (CellIssueCode.BelowBaseline or CellIssueCode.AboveBaseline)).ToList();
        CellValidator.TryNumber(result.Value, out var number);
        if (BoxNames.LimitOf(BoxNames.GiftTable, field) is { } limits && (number < limits.Min || number > limits.Max))
        {
            issues.Add(new CellIssue(CellIssueCode.OutOfRange, true, limits.Min.ToString(CultureInfo.InvariantCulture) + ".." + limits.Max.ToString(CultureInfo.InvariantCulture)));
            return result with { Issues = issues };
        }

        if (number > 0 && BoxNames.IsItemField(BoxNames.GiftTable, field) && ItemExists is { } exists && !exists((int)number))
        {
            issues.Add(new CellIssue(CellIssueCode.UnknownItem, false, result.Value));
        }

        return result with { Issues = issues };
    }
}
