using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.DataCatalog;

public sealed class SwappableMonsterParamLookup : IMonsterParamLookup
{
    private IMonsterParamLookup _current;

    public SwappableMonsterParamLookup(IMonsterParamLookup initial)
    {
        ArgumentNullException.ThrowIfNull(initial);
        _current = initial;
    }

    public IReadOnlyCollection<MonsterParamEntry> All => Volatile.Read(ref _current).All;

    public int Count => Volatile.Read(ref _current).Count;

    public MonsterParamEntry? GetById(int monsterId) => Volatile.Read(ref _current).GetById(monsterId);

    public void Swap(IMonsterParamLookup next)
    {
        ArgumentNullException.ThrowIfNull(next);
        Volatile.Write(ref _current, next);
    }
}
