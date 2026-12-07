namespace tPoseidon.Core.Data;

public sealed class RunAwayHitLedger
{
    public const int SweepIntervalMs = 1000;
    public const int ExpireMs = 50000;
    public const int LowLifeDivisor = 3;

    private readonly object _lock = new();
    private readonly SortedDictionary<long, Entry> _entries = new();
    private long _sinceSweepMs;
    private long _lastAdvanceMs = long.MinValue;
    private ushort _pendingHitter;

    public int Count
    {
        get { lock (_lock) return _entries.Count; }
    }

    public ushort PendingHitter
    {
        get { lock (_lock) return _pendingHitter; }
    }

    public void Record(long playerKey, ushort playerEntityId, bool killing, long nowMs)
    {
        lock (_lock)
        {
            if (_entries.TryGetValue(playerKey, out var existing))
            {
                existing.Hits++;
                existing.Killing = killing;
                existing.AtMs = nowMs;
                return;
            }
            _entries[playerKey] = new Entry { EntityId = playerEntityId, Hits = 1, Killing = killing, AtMs = nowMs };
        }
    }

    public void ArmLowLife(ushort hitterEntityId)
    {
        lock (_lock) _pendingHitter = hitterEntityId;
    }

    public ushort TakePendingHitter()
    {
        lock (_lock)
        {
            var hitter = _pendingHitter;
            _pendingHitter = 0;
            return hitter;
        }
    }

    public static bool IsLowLife(long hpAfterHit, long maxHp) => hpAfterHit <= maxHp / LowLifeDivisor;

    public void Advance(long nowMs)
    {
        lock (_lock)
        {
            if (_lastAdvanceMs == long.MinValue)
            {
                _lastAdvanceMs = nowMs;
                return;
            }
            _sinceSweepMs += nowMs - _lastAdvanceMs;
            _lastAdvanceMs = nowMs;
            if (_sinceSweepMs < SweepIntervalMs) return;
            _sinceSweepMs = 0;
            if (_entries.Count == 0) return;
            foreach (var key in _entries.Where(pair => nowMs - pair.Value.AtMs >= ExpireMs).Select(pair => pair.Key).ToArray())
            {
                _entries.Remove(key);
            }
        }
    }

    public (long PlayerKey, ushort EntityId)? Top()
    {
        lock (_lock)
        {
            KeyValuePair<long, Entry>? best = null;
            foreach (var pair in _entries)
            {
                if (best is null)
                {
                    best = pair;
                    continue;
                }
                var held = best.Value.Value;
                if (held.Hits > pair.Value.Hits) continue;
                if (held.Hits < pair.Value.Hits || pair.Value.Killing) best = pair;
            }
            return best is { } top ? (top.Key, top.Value.EntityId) : null;
        }
    }

    private sealed class Entry
    {
        public ushort EntityId;
        public int Hits;
        public bool Killing;
        public long AtMs;
    }
}
