namespace tPoseidon.Core.Data;

public interface IDrillRankStore
{
    void Report(ulong characterId, int depthSum, int finds, DateTimeOffset at);
}
