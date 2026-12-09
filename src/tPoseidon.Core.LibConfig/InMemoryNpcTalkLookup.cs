namespace tPoseidon.Core.LibConfig;

public sealed class InMemoryNpcTalkLookup : INpcTalkLookup
{
    private readonly Dictionary<(int PosId, string Map), NpcTalkEntry> _byPosAndMap;
    private readonly Dictionary<int, NpcTalkEntry> _firstByType;
    private readonly Dictionary<string, List<NpcTalkEntry>> _byMap;

    public InMemoryNpcTalkLookup(IEnumerable<NpcTalkEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _byPosAndMap = new Dictionary<(int, string), NpcTalkEntry>();
        _firstByType = new Dictionary<int, NpcTalkEntry>();
        _byMap = new Dictionary<string, List<NpcTalkEntry>>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            _byPosAndMap[(entry.PosId, entry.MapName)] = entry;

            if (!_firstByType.ContainsKey(entry.Type))
            {
                _firstByType[entry.Type] = entry;
            }

            if (!_byMap.TryGetValue(entry.MapName, out var list))
            {
                list = new List<NpcTalkEntry>();
                _byMap[entry.MapName] = list;
            }
            list.Add(entry);
        }

        foreach (var map in _byMap.Keys.ToArray())
        {
            _byMap[map] = _byMap[map].OrderBy(row => row.PosId).ToList();
        }
    }


    public void Add(NpcTalkEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _byPosAndMap[(entry.PosId, entry.MapName)] = entry;
        _firstByType.TryAdd(entry.Type, entry);
        if (!_byMap.TryGetValue(entry.MapName, out var list))
        {
            list = new List<NpcTalkEntry>();
            _byMap[entry.MapName] = list;
        }
        list.RemoveAll(row => row.PosId == entry.PosId);
        list.Add(entry);
        list.Sort((left, right) => left.PosId.CompareTo(right.PosId));
    }

    public NpcTalkEntry? GetByPosOnMap(int posId, string mapName)
    {
        return _byPosAndMap.TryGetValue((posId, mapName), out var entry) ? entry : null;
    }

    public NpcTalkEntry? GetByTypeAnyMap(int npcType)
    {
        return _firstByType.TryGetValue(npcType, out var entry) ? entry : null;
    }

    public IReadOnlyList<NpcTalkEntry> GetAllByMap(string mapName)
    {
        return _byMap.TryGetValue(mapName, out var list)
            ? list
            : Array.Empty<NpcTalkEntry>();
    }

    public int Count => _byPosAndMap.Count;
}
