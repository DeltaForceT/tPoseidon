namespace tPoseidon.Core.Data;

public static class CutReasons
{
    public const byte Cleared = 0;
    public const byte Limit = 3;
    public const int UpdateFailed = 101;
}

public interface ICharHackStore
{
    int Update(ulong characterId, byte hackIndex);

    IReadOnlyDictionary<ulong, byte> HackIndexes(IEnumerable<ulong> characterIds);
}
