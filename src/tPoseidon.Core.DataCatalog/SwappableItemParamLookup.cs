using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.DataCatalog;

public sealed class SwappableItemParamLookup : IItemParamLookup
{
    private IItemParamLookup _current;

    public SwappableItemParamLookup(IItemParamLookup initial)
    {
        ArgumentNullException.ThrowIfNull(initial);
        _current = initial;
    }

    public int Count => Volatile.Read(ref _current).Count;

    public ItemParamEntry? GetById(int itemId) => Volatile.Read(ref _current).GetById(itemId);

    public void Swap(IItemParamLookup next)
    {
        ArgumentNullException.ThrowIfNull(next);
        Volatile.Write(ref _current, next);
    }
}
