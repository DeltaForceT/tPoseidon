namespace tPoseidon.Core.LibConfig;

public sealed record GuardianRareTitleEntry(int RareType, string Title)
{
    public const string TableName = "GuardianRareTitle";
}
