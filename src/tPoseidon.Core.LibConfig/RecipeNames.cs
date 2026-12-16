using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public sealed record RecipeSlot(string ItemField, string? CountField, int Position);

public sealed record RecipeFieldGroup(string Key, IReadOnlyList<string> Fields);

public sealed record RecipeKind(
    string Table,
    string Family,
    string KeyField,
    string Space,
    IReadOnlyList<string> ResultFields,
    IReadOnlyList<RecipeSlot> Ingredients,
    string? ChanceField,
    string? FeeField,
    string? LevelField,
    string? NameField,
    int KeyLimit,
    bool KeyIsItem = false,
    IReadOnlyList<string>? Terms = null)
{
    public IReadOnlyList<string> ItemFields => [.. ResultFields, .. Ingredients.Select(slot => slot.ItemField)];

    public IReadOnlyList<string> CountFields => [.. Ingredients.Where(slot => slot.CountField is not null).Select(slot => slot.CountField!)];

    public bool HasResults => ResultFields.Count > 0;
}

public static class RecipeNames
{
    public const string PotionTable = "Compound_Potion";

    public const string RareTable = "Compound_Rare";

    public const string ThrowTable = "Compound_Throw";

    public const string ExchangeTable = "ExchangeShopContents";

    public const string SupportTable = "RefineSupportItemLevel";

    public const string RepairTable = "RepairInfo";

    public const string RefineMaterialPrefix = "ItemRefineTable";

    public const string ReformMaterialTable = "ItemReformTable";

    public const string ReformHelpTable = "EquipReform_HelpItem";

    public const string MeltingDropTable = "MeltingDropInfo";

    public const string MaturingTable = "Maturing_Compound";

    public const string MaturingHelpTable = "Maturing_Compound_Help";

    public const string FusionTable = "EquipFusionSupportItemTable";

    public const string CompoundFamily = "compound";

    public const string ExchangeFamily = "exchange";

    public const string RefineSupportFamily = "refinesupport";

    public const string RepairFamily = "repair";

    public const string RefineMaterialFamily = "refinematerial";

    public const string ReformFamily = "reform";

    public const string MeltingFamily = "melting";

    public const string MaturingFamily = "maturing";

    public const string FusionFamily = "fusion";

    public const string DescriptionField = "description";

    public const string CloneKey = "*clone";

    public const string NameField = "Name";

    public const string CommentField = "Comment";

    public const string AllCounts = "*counts";

    public const int KeyLimit = 65535;

    public const int ItemKeyLimit = int.MaxValue;

    public const int ShortLimit = 65535;

    public const int CountLimit = 255;

    public const int ChanceLimit = 100;

    public const int MaterialLevels = 13;

    public const int MaterialTypes = 7;

    public static IReadOnlyList<RecipeKind> Kinds { get; } = Build();

    public static IReadOnlyList<string> EditableTables { get; } = [.. Kinds.Select(kind => kind.Table)];

    public static IReadOnlyList<string> TextFields { get; } = [NameField, CommentField, DescriptionField];

    public static IReadOnlyDictionary<string, string> KeyFields { get; } = Kinds.ToDictionary(kind => kind.Table, kind => kind.KeyField, StringComparer.Ordinal);

    public static RecipeKind? KindOf(string table) => Kinds.FirstOrDefault(kind => string.Equals(kind.Table, table, StringComparison.Ordinal));

    public static IReadOnlyList<RecipeKind> SpaceOf(string table) =>
        KindOf(table) is { } kind ? [.. Kinds.Where(other => string.Equals(other.Space, kind.Space, StringComparison.Ordinal))] : [];

    public static IReadOnlyList<string> Families { get; } = [CompoundFamily, ExchangeFamily, RefineSupportFamily, RepairFamily, RefineMaterialFamily, ReformFamily, MeltingFamily, MaturingFamily, FusionFamily];

    public static IReadOnlyList<RecipeFieldGroup> GroupsOf(RecipeKind kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        var groups = new List<RecipeFieldGroup>();
        if (kind.ResultFields.Count > 0)
        {
            groups.Add(new RecipeFieldGroup("results", kind.ResultFields));
        }

        groups.Add(new RecipeFieldGroup("ingredients", [.. kind.Ingredients.SelectMany(slot => slot.CountField is null ? [slot.ItemField] : new[] { slot.ItemField, slot.CountField })]));
        var terms = new List<string>();
        if (kind.ChanceField is not null)
        {
            terms.Add(kind.ChanceField);
        }

        if (kind.FeeField is not null)
        {
            terms.Add(kind.FeeField);
        }

        if (kind.LevelField is not null)
        {
            terms.Add(kind.LevelField);
        }

        if (kind.Family == CompoundFamily)
        {
            terms.Add("WasteItem");
        }

        if (kind.Family == RefineSupportFamily)
        {
            terms.Add("MinRefineLevel");
            terms.Add("MaxRefineLevel");
        }

        if (kind.Family == RepairFamily)
        {
            terms.AddRange(["Type", "SubType", "NeoEquip"]);
        }

        if (kind.Family == RefineMaterialFamily)
        {
            terms.Add("MaxLv");
        }

        if (kind.Terms is not null)
        {
            terms.AddRange(kind.Terms);
        }

        groups.Add(new RecipeFieldGroup("terms", [.. terms.Distinct(StringComparer.Ordinal)]));
        return groups;
    }

    public static string GroupOf(RecipeKind kind, string field)
    {
        foreach (var group in GroupsOf(kind))
        {
            if (group.Fields.Contains(field, StringComparer.Ordinal))
            {
                return group.Key;
            }
        }

        return "other";
    }

    public static (double Min, double Max)? LimitOf(RecipeKind kind, string field)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (FieldLimits.TryGetValue(kind.Table + "/" + field, out var fixedLimit))
        {
            return fixedLimit;
        }

        if (kind.CountFields.Contains(field, StringComparer.Ordinal))
        {
            return (0, CountLimit);
        }

        if (string.Equals(kind.ChanceField, field, StringComparison.Ordinal) && kind.Family == CompoundFamily)
        {
            return (0, ChanceLimit);
        }

        if (string.Equals(kind.ChanceField, field, StringComparison.Ordinal))
        {
            return (0, double.MaxValue);
        }

        return null;
    }

    private static Dictionary<string, (double Min, double Max)> FieldLimits { get; } = new Dictionary<string, (double Min, double Max)>(StringComparer.Ordinal)
    {
        [ReformMaterialTable + "/MaxLv"] = (0, ShortLimit),
        [MeltingDropTable + "/MinValue"] = (0, ShortLimit),
        [MeltingDropTable + "/MaxValue"] = (0, ShortLimit),
        [MeltingDropTable + "/MeltingCost"] = (0, int.MaxValue),
        [FusionTable + "/SuccesRatio"] = (0, ChanceLimit),
    };

    public static string KeyText(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static List<RecipeKind> Build()
    {
        RecipeSlot[] five = [.. Enumerable.Range(1, 5).Select(position => new RecipeSlot($"ReqID{position}", $"ReqNum{position}", position))];
        string[] results = ["ResID1", "ResID2", "ResID3"];
        var kinds = new List<RecipeKind>();
        foreach (var table in new[] { PotionTable, RareTable, ThrowTable })
        {
            kinds.Add(new RecipeKind(table, CompoundFamily, "CompoundID", CompoundFamily, results, five, "Probability", "Fee", "ResLv", NameField, KeyLimit));
        }

        kinds.Add(new RecipeKind(ExchangeTable, ExchangeFamily, "ExchangeID", ExchangeFamily, results, five, null, "Fee", "ResLv", NameField, KeyLimit));
        kinds.Add(new RecipeKind(SupportTable, RefineSupportFamily, "ID", RefineSupportFamily, [], [new RecipeSlot("ItemId", "ItemCount", 1)], "Prob", null, "MinRefineLevel", null, KeyLimit));
        kinds.Add(new RecipeKind(RepairTable, RepairFamily, "ID", RepairFamily, [], [new RecipeSlot("RepairId", "RepairCnt", 1)], null, null, "RefineLv", null, KeyLimit));
        for (var type = 0; type < MaterialTypes; type++)
        {
            var slots = Enumerable.Range(1, MaterialLevels).Select(position => new RecipeSlot($"ItemIdLv{position}", $"ItemCntLv{position}", position)).ToArray();
            kinds.Add(new RecipeKind(RefineMaterialPrefix + type.ToString(CultureInfo.InvariantCulture), RefineMaterialFamily, "MinLv", RefineMaterialPrefix + type.ToString(CultureInfo.InvariantCulture), [], slots, null, null, "MinLv", null, KeyLimit));
        }

        kinds.Add(new RecipeKind(ReformMaterialTable, ReformFamily, "MinLv", ReformMaterialTable, [], [new RecipeSlot("ItemId", "ItemCnt", 1)], null, null, "MinLv", null, ShortLimit, false, ["MaxLv"]));
        kinds.Add(new RecipeKind(ReformHelpTable, ReformFamily, "ID", ReformHelpTable, [], [new RecipeSlot("ID", null, 1)], null, null, null, CommentField, ItemKeyLimit, true, ["minShift", "maxShift"]));
        kinds.Add(new RecipeKind(MeltingDropTable, MeltingFamily, "ID", MeltingDropTable, ["DropItem"], [], null, "MeltingCost", null, null, ShortLimit, false, ["MinValue", "MaxValue"]));
        kinds.Add(new RecipeKind(MaturingTable, MaturingFamily, "ItemId", MaturingTable, [], [new RecipeSlot("ItemId", "ItemNum", 1)], null, null, "EquipLv", null, ItemKeyLimit, true, ["EnableProperty", "MinAbility", "MaxAbility", "Import"]));
        kinds.Add(new RecipeKind(MaturingHelpTable, MaturingFamily, "ItemId", MaturingHelpTable, [], [new RecipeSlot("ItemId", null, 1)], null, null, null, DescriptionField, ItemKeyLimit, true, ["applyRatio", "minAbility", "maxAbility"]));
        kinds.Add(new RecipeKind(FusionTable, FusionFamily, "ItemId", FusionTable, [], [new RecipeSlot("ItemId", null, 1)], "SuccesRatio", null, null, CommentField, ItemKeyLimit, true, ["Catalyst"]));
        return kinds;
    }
}
