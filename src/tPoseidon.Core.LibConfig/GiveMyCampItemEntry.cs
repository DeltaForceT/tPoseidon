namespace tPoseidon.Core.LibConfig;

public sealed record GiveMyCampItemEntry(int Level, int ItemId)
{
    public const string TableName = "GiveMCItem";
}
