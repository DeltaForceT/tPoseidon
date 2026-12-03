namespace tPoseidon.Core.LibConfig;

public sealed record ExpMapEventEntry(int MapId, float ExpEvent, float TmEvent)
{
    public const string TableName = "ExpmapHelper";
}
