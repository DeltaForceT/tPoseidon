namespace tPoseidon.Core.Data;

public sealed class DealerLedger
{
    public const int Capacity = 20;

    private readonly object _lock = new();
    private readonly List<(ushort EntityId, uint Damage)> _entries = new();

    public void Record(ushort entityId, long damage)
    {
        if (damage <= 0) return;
        lock (_lock)
        {
            var index = _entries.FindIndex(entry => entry.EntityId == entityId);
            if (index >= 0)
            {
                _entries[index] = (entityId, unchecked(_entries[index].Damage + (uint)damage));
                return;
            }
            if (_entries.Count >= Capacity) return;
            _entries.Add((entityId, unchecked((uint)damage)));
        }
    }

    public IReadOnlyList<(ushort EntityId, uint Damage)> Snapshot()
    {
        lock (_lock) return _entries.ToArray();
    }
}
