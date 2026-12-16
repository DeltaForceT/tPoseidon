namespace tPoseidon.Core.LibConfig;

public sealed record ItemName(int Id, string Name, string Table, ItemParamEntry Definition);

public sealed class ItemNames
{
    public const string ItemTable = "ItemParam2";
    public const string ExtendedTable = "ItemParamEx";
    public const string Extended2Table = "ItemParamEx2";
    public const string CashTable = "ItemParamCM2";

    public const string SetTable = "SetItemParam";
    public const string FashionSetTable = "CMSetItemParam";
    public const string AttributeTable = "Item_Attribute";

    public static IReadOnlyList<string> Tables { get; } = new[] { ItemTable, ExtendedTable, Extended2Table, CashTable };

    public const string GearKeyField = "ItemId";

    public static IReadOnlyList<string> GearTables { get; } = new[] { "Equip_Property", SpeedItemParamEntry.TableName };

    public static IReadOnlyList<string> CompanionTables { get; } = new[] { SetTable, FashionSetTable, AttributeTable };

    public static IReadOnlyList<string> EditableTables { get; } = new[] { ItemTable, ExtendedTable, Extended2Table, CashTable, SetTable, FashionSetTable, AttributeTable };

    private readonly Dictionary<int, ItemName> _names;

    public ItemNames(IEnumerable<(string Table, ItemParamEntry Entry)> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var names = new Dictionary<int, ItemName>();
        foreach (var (table, entry) in entries)
        {
            if (!string.IsNullOrWhiteSpace(entry.Name)) names.TryAdd(entry.Id, new ItemName(entry.Id, entry.Name.Trim(), table, entry));
        }
        _names = names;
    }

    public int Count => _names.Count;

    public IReadOnlyCollection<ItemName> All => _names.Values;

    public ItemName? Find(int itemIndex) => _names.GetValueOrDefault(itemIndex);

    public string? Of(int itemIndex) => _names.TryGetValue(itemIndex, out var name) ? name.Name : null;

}
