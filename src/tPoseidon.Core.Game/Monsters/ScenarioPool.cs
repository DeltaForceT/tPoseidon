namespace tPoseidon.Core.Game.Monsters;

public sealed class ScenarioPool
{
    public const int KrSize = 3;

    private readonly HashSet<(ushort Map, ushort Key)> _used = new();

    public ScenarioPool(int size = KrSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        Size = size;
    }

    public int Size { get; }

    public int Used => _used.Count;

    public bool TryEnter(ushort map, ushort key)
    {
        if (_used.Contains((map, key))) return true;
        if (_used.Count >= Size) return false;
        _used.Add((map, key));
        return true;
    }

    public void Release(ushort map, ushort key) => _used.Remove((map, key));
}
