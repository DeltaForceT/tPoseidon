using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public sealed partial class ItemEditorSession
{
    public const string SetTable = ItemNames.SetTable;

    public const string FashionSetTable = ItemNames.FashionSetTable;

    public const string AttributeTable = ItemNames.AttributeTable;

    private static readonly string[] SetMemberPrefixes = ["ItemID", "Item"];

    public IReadOnlyList<int> EquipTypes => [.. All().Select(item => item.Type).Where(EquipmentFields.IsWearable).Distinct().Order()];

    public IReadOnlyList<EquipGroup> EquipGroups(string table) => EquipmentFields.Arrange(Columns(table).Where(column => !column.IsKey).Select(column => column.Name));

    public bool IsWearable(string table, int id) => Exists(table, id) && EquipmentFields.IsWearable(Number(table, id, "Type"));

    public ItemListItem? FindById(int id)
    {
        if (id <= 0)
        {
            return null;
        }

        foreach (var table in ItemNames.Tables)
        {
            if (Describe(table, id) is { } item)
            {
                return item;
            }
        }

        return null;
    }

    public EquipLook LookOf(string table, int id)
    {
        var pivot = Wide(Value(table, id, EquipmentFields.PivotField));
        return new EquipLook(
            id,
            Number(table, id, "Type"),
            Number(table, id, "SubType"),
            pivot != 0 ? (uint)pivot : (uint)id,
            Value(table, id, EquipmentFields.EquipFileField).Trim(),
            Value(table, id, EquipmentFields.PartFileField).Trim(),
            EquipmentFields.FlagsOf(Value(table, id, EquipmentFields.HideField)),
            EquipmentFields.FlagsOf(Value(table, id, EquipmentFields.WearersField)));
    }

    public IReadOnlyList<EquipLookChoice> LookChoices(string table, int id, string? query = null, int limit = 200)
    {
        var type = Number(table, id, "Type");
        var terms = (query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var choices = new List<EquipLookChoice>();
        foreach (var item in All())
        {
            if (item.Type != type || item.Table == table && item.Id == id)
            {
                continue;
            }

            var file = Value(item.Table, item.Id, EquipmentFields.EquipFileField).Trim();
            if (file.Length == 0 || terms.Length > 0 && !terms.All(term => item.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || file.Contains(term, StringComparison.OrdinalIgnoreCase) || item.Id.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.Ordinal)))
            {
                continue;
            }

            var pivot = PivotKeyOf(item.Table, item.Id);
            var part = Value(item.Table, item.Id, EquipmentFields.PartFileField).Trim();
            var palette = (int)Wide(Value(item.Table, item.Id, EquipmentFields.PaletteField));
            if (!seen.Add(file + "|" + pivot.ToString(CultureInfo.InvariantCulture) + "|" + part + "|" + palette.ToString(CultureInfo.InvariantCulture)))
            {
                continue;
            }

            choices.Add(new EquipLookChoice(item.Table, item.Id, item.Name, file, part, pivot, palette, Value(item.Table, item.Id, EquipmentFields.HideField).Trim(), item.MinLevel));
            if (choices.Count >= limit)
            {
                break;
            }
        }

        return choices;
    }

    public CellSetResult CopyLook(string table, int id, string fromTable, int fromId)
    {
        if (Describe(fromTable, fromId) is null)
        {
            return new CellSetResult(false, string.Empty, [new CellIssue(CellIssueCode.NoSuchCell, true, fromTable + "/" + Key(fromId))]);
        }

        var plan = new List<(string Field, string Value)>
        {
            (EquipmentFields.EquipFileField, Value(fromTable, fromId, EquipmentFields.EquipFileField)),
            (EquipmentFields.PivotField, PivotKeyOf(fromTable, fromId).ToString(CultureInfo.InvariantCulture)),
            (EquipmentFields.PaletteField, Value(fromTable, fromId, EquipmentFields.PaletteField)),
            (EquipmentFields.PartFileField, Value(fromTable, fromId, EquipmentFields.PartFileField)),
            (EquipmentFields.HideField, Value(fromTable, fromId, EquipmentFields.HideField)),
        };
        return SetMany(table, id, plan);
    }

    public IReadOnlyList<EquipSetInfo> SetsOf(int itemId)
    {
        var found = new List<EquipSetInfo>();
        foreach (var set in SetTables.SelectMany(AllSetRefs))
        {
            var members = MembersOf(set);
            if (members.Contains(itemId))
            {
                found.Add(new EquipSetInfo(set.Table, set.Id, SetName(set), members, set.Table == SetTable ? SetBonuses(set.Id) : []));
            }
        }

        return found;
    }

    public IReadOnlyList<int> SetMembers(int setId) =>
        [.. Columns(SetTable).Where(column => IsMemberColumn(column.Name)).OrderBy(column => MemberSlot(column.Name)).Select(column => (int)Wide(Value(SetTable, setId, column.Name))).Where(member => member > 0).Distinct()];

    public IReadOnlyList<string> SetMemberFields => [.. Columns(SetTable).Where(column => IsMemberColumn(column.Name)).OrderBy(column => MemberSlot(column.Name)).Select(column => column.Name)];

    public IReadOnlyList<string> SetBonusFields => [.. EquipmentFields.StatFields.Where(field => Column(SetTable, field) is not null)];

    public bool HasAttributes(int itemId) => _rows.TryGetValue(AttributeTable, out var rows) && rows.ContainsKey(itemId) || _draft.IsAdded(AttributeTable, Key(itemId));

    public IReadOnlyList<string> AttributeFields => [.. Columns(AttributeTable).Where(column => !column.IsKey).Select(column => column.Name)];

    public IReadOnlyDictionary<string, string> Attributes(int itemId) =>
        HasAttributes(itemId) ? AttributeFields.ToDictionary(field => field, field => Value(AttributeTable, itemId, field), StringComparer.Ordinal) : new Dictionary<string, string>(StringComparer.Ordinal);

    public bool AddAttributes(int itemId)
    {
        if (HasAttributes(itemId) || !_rows.TryGetValue(AttributeTable, out var rows) || rows.Count == 0)
        {
            return false;
        }

        var before = _draft.Clone();
        _draft.AddRow(AttributeTable, Key(itemId), Key(rows.Keys.First()));
        foreach (var field in AttributeFields)
        {
            if (Wide(Original(AttributeTable, itemId, field)) != 0)
            {
                Write(AttributeTable, itemId, field, "0");
            }
        }

        Remember(before);
        return true;
    }

    public bool RemoveAttributes(int itemId)
    {
        if (!_draft.IsAdded(AttributeTable, Key(itemId)))
        {
            return false;
        }

        var before = _draft.Clone();
        _draft.RemoveRow(AttributeTable, Key(itemId));
        Remember(before);
        return true;
    }

    private IReadOnlyList<EquipSetBonus> SetBonuses(int setId) =>
        [.. SetBonusFields.Select(field => new EquipSetBonus(field, Value(SetTable, setId, field).Trim())).Where(bonus => bonus.Value is not ("" or "0"))];

    private static int MemberSlot(string name) => int.TryParse(name.AsSpan(name.StartsWith("ItemID", StringComparison.Ordinal) ? 6 : 4), NumberStyles.None, CultureInfo.InvariantCulture, out var slot) ? slot : 0;

    private int PivotKeyOf(string table, int id)
    {
        var pivot = Wide(Value(table, id, EquipmentFields.PivotField));
        return pivot != 0 ? (int)pivot : id;
    }

    private static long Wide(string text) =>
        long.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private CellSetResult SetMany(string table, int id, IReadOnlyList<(string Field, string Value)> plan)
    {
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

    internal static bool IsMemberColumn(string name) =>
        SetMemberPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal) && name.Length > prefix.Length && name[prefix.Length..].All(char.IsDigit));
}
