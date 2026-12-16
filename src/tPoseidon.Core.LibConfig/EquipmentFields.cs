using System.Globalization;

namespace tPoseidon.Core.LibConfig;

public sealed record EquipGroup(string Key, IReadOnlyList<string> Fields);

public sealed record EquipLook(int Id, int Type, int SubType, uint PivotKey, string EquipFile, string PartFile, uint HideMask, uint CharacterTypes);

public sealed record EquipLookChoice(string Table, int Id, string Name, string EquipFile, string PartFile, int Pivot, int Palette, string HideHat, int Level);

public sealed record EquipSetBonus(string Field, string Value);

public sealed record EquipSetInfo(string Table, int Id, string Name, IReadOnlyList<int> Members, IReadOnlyList<EquipSetBonus> Bonuses);

public static class EquipmentFields
{
    public const string EquipFileField = "EquipFileName";

    public const string PivotField = "PivotID";

    public const string PaletteField = "PaletteId";

    public const string PartFileField = "PartFileName";

    public const string HideField = "HideHat";

    public const string WearersField = "ChrTypeFlags";

    public const string LevelField = "MinLevel";

    public const string SetField = "SetItemID";

    public const string WearGroup = "wear";

    public const string StatsGroup = "stats";

    public const string UpgradeGroup = "upgrade";

    public const string LookGroup = "look";

    public const string RulesGroup = "rules";

    public const string OtherGroup = "other";

    public const int CharacterTypes = 27;

    public static IReadOnlyList<int> WearableTypes { get; } = [2, 3, 4, 5, 6, 7, 8, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 34];

    public static IReadOnlyList<string> LookFields { get; } = [EquipFileField, PivotField, PaletteField, PartFileField, HideField];

    public static IReadOnlyList<string> StatFields { get; } = ["APPlus", "ACPlus", "DXPlus", "MAPlus", "MDPlus", "DAPlus", "LKPlus", "DPPlus", "HVPlus", "MaxHPPlus", "MaxMPPlus", "MaxWTPlus"];

    public static IReadOnlyList<EquipGroup> Groups { get; } =
    [
        new(WearGroup, [LevelField, "MinStatType", "MinStatLv", WearersField, "ChrGender", "ChrFTypeFlag", "Weight", "Value", "Ncash"]),
        new(StatsGroup, [.. new[] { "APPlus", "ACPlus", "DXPlus", "MAPlus", "MDPlus", "DAPlus", "LKPlus", "DPPlus", "HVPlus", "MaxHPPlus", "MaxMPPlus", "MaxWTPlus", "HPRecoveryRate", "MPRecoveryRate", "AP", "HP", "HPCon", "MP", "MPCon" }]),
        new(UpgradeGroup, ["Life", "RefineIndex", "RefineType", "CompoundSlot", "ReformCount", SetField, "GroupId", "CardNum", "CardGenGrade", "CardGenParam", "DailyGenCnt"]),
        new(LookGroup, [EquipFileField, PivotField, PaletteField, PartFileField, HideField, "FileName", "BundleNum", "InvFileName", "InvBundleNum", "CmtFileName", "CmtBundleNum", "ShopFileName", "ShopBundleNum"]),
        new(RulesGroup, ["Class", "Type", "SubType", "ItemFType", "Options", "OptionsEx", "GroundFlags", "SystemFlags", "ExistType", "Effect", "EffectFlags2", "SelRange", "Depth", "Delay", "Money", "NewCM", "FamCM"]),
    ];

    public static bool IsWearable(int type) => WearableTypes.Contains(type);

    public static IReadOnlyList<EquipGroup> Arrange(IEnumerable<string> available)
    {
        ArgumentNullException.ThrowIfNull(available);
        var have = available.ToList();
        var used = new HashSet<string>(StringComparer.Ordinal) { ItemEditorSession.KeyField, ItemEditorSession.NameField, ItemEditorSession.CommentField };
        var groups = new List<EquipGroup>();
        foreach (var group in Groups)
        {
            var fields = group.Fields.Where(field => have.Contains(field, StringComparer.Ordinal) && used.Add(field)).ToList();
            if (fields.Count > 0)
            {
                groups.Add(new EquipGroup(group.Key, fields));
            }
        }

        var rest = have.Where(field => used.Add(field)).ToList();
        if (rest.Count > 0)
        {
            groups.Add(new EquipGroup(OtherGroup, rest));
        }

        return groups;
    }

    public static IReadOnlyList<int> WearerTypes(uint flags) => flags == 0 ? [] : [.. Enumerable.Range(1, CharacterTypes).Where(type => (flags & (1u << (type - 1))) != 0)];

    public static uint FlagsOf(string text)
    {
        uint flags = 0;
        foreach (var part in (text ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (uint.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var bit))
            {
                flags |= bit;
            }
        }

        return flags;
    }

    public static string TextOf(uint flags) =>
        flags == 0 ? "0" : string.Join('/', Enumerable.Range(0, 32).Select(bit => 1u << bit).Where(bit => (flags & bit) != 0).Select(bit => bit.ToString(CultureInfo.InvariantCulture)));

    public static uint WithWearer(uint flags, int characterType, bool wears) =>
        characterType is < 1 or > CharacterTypes ? flags : wears ? flags | (1u << (characterType - 1)) : flags & ~(1u << (characterType - 1));
}
