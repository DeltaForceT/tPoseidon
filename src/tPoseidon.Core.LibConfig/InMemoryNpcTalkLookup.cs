namespace tPoseidon.Core.LibConfig;

public sealed class InMemoryNpcTalkLookup : INpcTalkLookup
{
    private volatile State _state;

    public InMemoryNpcTalkLookup(IEnumerable<NpcTalkEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _state = Build(entries);
    }

    public void Replace(IEnumerable<NpcTalkEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _state = Build(entries);
    }

    public void Add(NpcTalkEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var state = _state;
        state.ByPosAndMap[(entry.PosId, entry.MapName)] = entry;
        state.FirstByType.TryAdd(entry.Type, entry);
        if (!state.ByMap.TryGetValue(entry.MapName, out var list))
        {
            list = new List<NpcTalkEntry>();
            state.ByMap[entry.MapName] = list;
        }
        list.RemoveAll(row => row.PosId == entry.PosId);
        list.Add(entry);
        list.Sort((left, right) => left.PosId.CompareTo(right.PosId));
    }

    public NpcTalkEntry? GetByPosOnMap(int posId, string mapName)
    {
        return _state.ByPosAndMap.TryGetValue((posId, mapName), out var entry) ? entry : null;
    }

    public NpcTalkEntry? GetByTypeAnyMap(int npcType)
    {
        return _state.FirstByType.TryGetValue(npcType, out var entry) ? entry : null;
    }

    public IReadOnlyList<NpcTalkEntry> GetAllByMap(string mapName)
    {
        return _state.ByMap.TryGetValue(mapName, out var list)
            ? list
            : Array.Empty<NpcTalkEntry>();
    }

    public int Count => _state.ByPosAndMap.Count;

    private static State Build(IEnumerable<NpcTalkEntry> entries)
    {
        var state = new State();
        foreach (var entry in entries)
        {
            state.ByPosAndMap[(entry.PosId, entry.MapName)] = entry;

            if (!state.FirstByType.ContainsKey(entry.Type))
            {
                state.FirstByType[entry.Type] = entry;
            }

            if (!state.ByMap.TryGetValue(entry.MapName, out var list))
            {
                list = new List<NpcTalkEntry>();
                state.ByMap[entry.MapName] = list;
            }
            list.Add(entry);
        }

        foreach (var map in state.ByMap.Keys.ToArray())
        {
            state.ByMap[map] = state.ByMap[map].OrderBy(row => row.PosId).ToList();
        }
        return state;
    }

    private sealed class State
    {
        public Dictionary<(int PosId, string Map), NpcTalkEntry> ByPosAndMap { get; } = new();

        public Dictionary<int, NpcTalkEntry> FirstByType { get; } = new();

        public Dictionary<string, List<NpcTalkEntry>> ByMap { get; } = new(StringComparer.Ordinal);
    }
}
