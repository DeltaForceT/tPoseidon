using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public enum BoxKind
{
    Gift,
    Random,
    Key,
    Part,
}

public static class BoxNames
{
    public const string PresentTable = PresentItemEntry.TableName;

    public const string BonusTable = BonusPresentEntry.TableName;

    public const string KeyboxTable = KeyboxEntry.TableName;

    public const string KeyRateTable = KeyRateEntry.TableName;

    public const string GiftTable = "PostBoxLevelUpGiftInfo";

    public const string SpeciesTable = "ChrTypeInfo";

    public const string GiftLevelField = "Level";

    public const string GiftJobsField = "ChrType";

    public const string GiftSenderField = "Sender";

    public const string GiftTitleField = "Title";

    public const string GiftMessageField = "Message";

    public const string GiftAllCounts = "*giftcounts";

    public const int GiftJobTypes = LevelUpGiftEntry.MaskedTypes;

    public const int GiftSpecies = 9;

    public const int GiftSenderLimit = 17;

    public const int GiftTitleLimit = 50;

    public const int GiftMessageLimit = 300;

    public const int GiftCountLimit = short.MaxValue;

    public const int GiftLevelLimit = 255;

    public const string TypeField = "Type";

    public const string DrawsField = "DropCnt";

    public const string SelectField = "SelectItemId";

    public const string PickField = "PickBonusPresentId";

    public const string UnpickField = "UnpickBonusPresentId";

    public const string KeysField = "KeyItemID";

    public const string OnlyKeyField = "OnlyKeyitem";

    public const string NormalField = "NoramlItemID";

    public const string RareAField = "RareItemID_TypeA";

    public const string RareBField = "RareItemID_TypeB";

    public const string RareBRateField = "RareItem_TypeB_Droprate";

    public const string RaiseField = "RaiseDroprate";

    public const string AllWeights = "*weights";

    public const string AllCounts = "*counts";

    public const int Slots = PresentItemEntry.DropColumns;

    public const int WeightedType = 0;

    public const int DistinctType = 1;

    public const int InOrderType = 2;

    public const int WeightLimit = 100_000_000;

    public const int CountLimit = 65535;

    public const int DrawLimit = 255;

    public const int PercentLimit = 100;

    public static IReadOnlyList<string> BoxOnlyTables { get; } = [PresentTable, BonusTable, KeyboxTable, KeyRateTable];

    public static IReadOnlyList<string> Tables { get; } = [PresentTable, BonusTable, KeyboxTable, KeyRateTable, GiftTable];

    public static IReadOnlyList<string> EditableTables { get; } = Tables;

    public static IReadOnlyDictionary<string, string> KeyFields { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [PresentTable] = "Id",
        [BonusTable] = "PresentId",
        [KeyboxTable] = "KeyBoxID",
        [KeyRateTable] = "ItemID",
        [GiftTable] = "Id",
    };

    public static IReadOnlyList<string> RowTables { get; } = [PresentTable, BonusTable, KeyboxTable];

    public static IReadOnlyList<string> LinkFields { get; } = [PickField, UnpickField, NormalField, RareAField, RareBField];

    public static IReadOnlyList<string> BonusFields { get; } = [SelectField, PickField, UnpickField];

    public static IReadOnlyList<string> KeyboxFields { get; } = [KeysField, OnlyKeyField, NormalField, RareAField, RareBField, RareBRateField];

    public static string GiftItemField(int slot) => "ItemId_" + slot.ToString("00", CultureInfo.InvariantCulture);

    public static string GiftCountField(int slot) => "ItemCount_" + slot.ToString("00", CultureInfo.InvariantCulture);

    public static string GiftNameField(int slot) => "ItemName_" + slot.ToString("00", CultureInfo.InvariantCulture);

    public static int TypeOf(int species, int tier) => (tier - 1) * GiftSpecies + species;

    public static int SpeciesOf(int type) => (type - 1) % GiftSpecies + 1;

    public static int TierOf(int type) => (type - 1) / GiftSpecies + 1;

    public static int MaskOf(IEnumerable<int> types)
    {
        var mask = 0;
        foreach (var type in types)
        {
            if (type is >= 1 and <= GiftJobTypes)
            {
                mask |= 1 << (type - 1);
            }
        }

        return mask;
    }

    public static IReadOnlyList<int> TypesOf(int mask) => [.. Enumerable.Range(1, GiftJobTypes).Where(type => (mask & (1 << (type - 1))) != 0)];

    public static string MaskText(int mask) => string.Join('/', TypesOf(mask).Select(type => (1L << (type - 1)).ToString(CultureInfo.InvariantCulture)));

    public static int ParseMask(string text)
    {
        var mask = 0;
        foreach (var part in (text ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var flag))
            {
                mask |= flag;
            }
        }

        return mask;
    }

    public static string DropField(int slot) => "DropId_" + slot.ToString(CultureInfo.InvariantCulture);

    public static string WeightField(int slot) => "DropRate_" + slot.ToString(CultureInfo.InvariantCulture);

    public static string CountOf(int slot) => "ItemCnt_" + slot.ToString(CultureInfo.InvariantCulture);

    public static string Family(string field)
    {
        var cut = field.LastIndexOf('_');
        return cut > 0 && field[(cut + 1)..].All(char.IsDigit) && cut + 1 < field.Length ? field[..cut] : field;
    }

    public static bool IsItemField(string table, string field) =>
        table == PresentTable && Family(field) == "DropId"
        || table == BonusTable && field == SelectField
        || table == KeyRateTable && field == "ItemID"
        || table == GiftTable && Family(field) == "ItemId";

    public static bool IsLinkField(string table, string field) => (table == BonusTable || table == KeyboxTable) && LinkFields.Contains(field, StringComparer.Ordinal);

    public static (double Min, double Max)? LimitOf(string table, string field)
    {
        if (table == PresentTable)
        {
            return Family(field) switch
            {
                "DropRate" => (0, WeightLimit),
                "ItemCnt" => (0, CountLimit),
                "DropId" => (0, int.MaxValue),
                _ => field == DrawsField ? (0, DrawLimit) : field == TypeField ? (0, InOrderType) : null,
            };
        }

        if (table == KeyboxTable)
        {
            return field switch
            {
                OnlyKeyField => (0, 1),
                RareBRateField => (0, PercentLimit),
                _ => LinkFields.Contains(field, StringComparer.Ordinal) ? (0, int.MaxValue) : null,
            };
        }

        if (table == BonusTable)
        {
            return (0, int.MaxValue);
        }

        if (table == GiftTable)
        {
            return field == GiftLevelField ? (1, GiftLevelLimit) : Family(field) switch
            {
                "ItemId" => (0, int.MaxValue),
                "ItemCount" => (1, GiftCountLimit),
                _ => null,
            };
        }

        return table == KeyRateTable && field == RaiseField ? (0, PercentLimit) : null;
    }

    public static IReadOnlyList<int> KeyItems(string text)
    {
        var found = new List<int>();
        foreach (var part in (text ?? string.Empty).Split(KeyboxEntry.KeySeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && id > 0)
            {
                found.Add(id);
            }
        }

        return found;
    }

    public static bool KeysValid(string text) =>
        (text ?? string.Empty).Split(KeyboxEntry.KeySeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).All(part => int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && id > 0);

    public static string KeyText(int id) => id.ToString(CultureInfo.InvariantCulture);
}
