namespace tPoseidon.Core.LibConfig;

public sealed class InMemoryMonZoneLookup : IMonZoneLookup
{
    private volatile State _state;

    public InMemoryMonZoneLookup(IEnumerable<MonZoneEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _state = Build(entries);
    }

    public IReadOnlyCollection<MonZoneEntry> All => _state.All;

    public int Count => _state.All.Count;

    public void Replace(IEnumerable<MonZoneEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _state = Build(entries);
    }

    public IReadOnlyList<MonZoneEntry> GetByMap(string mapName)
        => _state.ByMap.TryGetValue(mapName, out var v) ? v : (IReadOnlyList<MonZoneEntry>)Array.Empty<MonZoneEntry>();

    private static State Build(IEnumerable<MonZoneEntry> entries)
    {
        var list = entries.ToList();
        var byMap = new Dictionary<string, List<MonZoneEntry>>(StringComparer.Ordinal);
        foreach (var e in list)
        {
            if (!byMap.TryGetValue(e.MapName, out var bucket))
            {
                bucket = new List<MonZoneEntry>();
                byMap[e.MapName] = bucket;
            }
            bucket.Add(e);
        }
        return new State(list, byMap);
    }

    private sealed record State(IReadOnlyList<MonZoneEntry> All, Dictionary<string, List<MonZoneEntry>> ByMap);
}
