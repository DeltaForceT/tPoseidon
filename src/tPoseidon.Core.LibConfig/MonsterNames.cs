namespace tPoseidon.Core.LibConfig;

public sealed record MonsterFieldGroup(string Key, IReadOnlyList<string> Fields);

public static class MonsterNames
{
    public const string Table = "MonsterParamEx2";

    public const string LookTable = "CharacterInfo";

    public const int KeyLimit = 18037;

    public const string KeyField = "ID";

    public const string NameField = "Name";

    public const string BossField = "IsBoss";

    public const string DropIndexField = "ItemDropIdx";

    public const string DropCountField = "ItemDropCnt";

    public const string LevelField = "Level";

    public const string TypeField = "Type";

    public const string HpField = "MaxHpLv";

    public const string ExpField = "EXP";

    public const string SpriteField = "FileName";

    public const string HitsField = "HitsPerSwing";

    public const int MaxHits = 10;

    public static IReadOnlyList<string> EditableTables { get; } = [Table, LookTable];

    public static IReadOnlyList<string> TextFields { get; } = [NameField, "Name_Eng", "Comment", "Description"];

    public static IReadOnlyList<string> LookFields { get; } = [SpriteField, "PartName", "PivotFileName", "SizeOnStop", "SizeOnMove", "MinAtkRange", "MaxAtkRange", "ChaseRange"];

    public static IReadOnlyList<string> CopiedLookFields { get; } = [SpriteField, "PartName", "PivotFileName", "SizeOnStop", "SizeOnMove"];

    public static IReadOnlyList<MonsterFieldGroup> Groups { get; } =
    [
        new("identity", [TypeField, LevelField, BossField, "MonFtype"]),
        new("stats", [HpField, "MaxMpLv", "ApLv", "AcLv", "DxLv", "DpLv", "MaLv", "MdLv", "MaxWtLv", "DaLv", "LkLv", "HvLv", "HpRegen", "MpRegen"]),
        new("rewards", [ExpField, "TM", "GMin", "GMax", "GelderRate", "ItemDropCnt", DropIndexField]),
        new("speed", ["WalkSpeed", "RunSpeed", "MaxStay", "MinStay", "ChaseTime"]),
        new("ai", [HitsField, "aiViewRange", "aiAttackDispos", "aiTargetSetting1", "aiTargetSetting2", "aiDamageResponse", "aiDamageSpecial", "aiAtackLater", "aiGroupPolicy", "aiHelpResponse", "aiRetreatKind", "aiMoveArea", "aiMoveKind", "aiRetreatArea", "aiRetreatHp", "Speech", "DoesCntMonRetr", "RetrMonNum", "TacticsTable"]),
        new("resist", ["FireR", "WaterR", "WindR", "EarthR", "ElecR", "LightR", "DarkR", "NoPropR", "PhysicalR", "GunR", "ShadowR", "PropertyInfo", "PropertyType", "PropertyRatio", "ProtectTable", "AccFormula", "DebuffSet", "DamageSkill", "DamageSkillEffect"]),
    ];

    public static Func<int, string, bool> Mask(PackOverrides pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        return (id, field) => pack.Sets(Table, id.ToString(System.Globalization.CultureInfo.InvariantCulture), field);
    }

    public static IReadOnlyDictionary<int, int> PackHits(PackOverrides pack)
    {
        ArgumentNullException.ThrowIfNull(pack);
        return pack.IntCells(Table, HitsField);
    }

    public static string GroupOf(string field)
    {
        foreach (var group in Groups)
        {
            if (group.Fields.Contains(field, StringComparer.Ordinal))
            {
                return group.Key;
            }
        }

        return "other";
    }
}
