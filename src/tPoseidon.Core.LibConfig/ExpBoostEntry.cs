namespace tPoseidon.Core.LibConfig;

public sealed record ExpBoostEntry(int ItemId, float ExpAdvantage, float ExpPenalty, float TmAdvantage, float TmPenalty)
{
    public const string TableName = "Item_ExpParam";
}
