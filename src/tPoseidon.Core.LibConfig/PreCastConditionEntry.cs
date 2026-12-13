namespace tPoseidon.Core.LibConfig;

public sealed record PreCastConditionEntry(int SkillId, float HpRate, float MpRate)
{
    public const string TableName = "PreESAICondition";
}
