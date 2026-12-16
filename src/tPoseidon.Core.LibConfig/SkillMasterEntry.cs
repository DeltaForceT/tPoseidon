namespace tPoseidon.Core.LibConfig;

public sealed record SkillMasterEntry(int SkillId, int ItemId, int ItemCount);

public static class SkillMasterNames
{
    public const string Table = "SkillMasterInfo";

    public const string KeyField = "SkillId";

    public const string ItemField = "ItemId";

    public const string CountField = "ItemCnt";

    public const int CountLimit = 9999;
}
