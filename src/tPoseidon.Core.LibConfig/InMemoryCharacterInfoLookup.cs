namespace tPoseidon.Core.LibConfig;

public sealed class InMemoryCharacterInfoLookup : ICharacterInfoLookup
{
    private volatile Dictionary<int, CharacterInfoEntry> _byId;

    public InMemoryCharacterInfoLookup(IEnumerable<CharacterInfoEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _byId = Build(entries);
    }

    public void Replace(IEnumerable<CharacterInfoEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _byId = Build(entries);
    }

    public CharacterInfoEntry? GetById(int id)
        => _byId.TryGetValue(id, out var entry) ? entry : null;

    public int Count => _byId.Count;

    private static Dictionary<int, CharacterInfoEntry> Build(IEnumerable<CharacterInfoEntry> entries)
    {
        var byId = new Dictionary<int, CharacterInfoEntry>();
        foreach (var entry in entries)
        {
            byId[entry.Id] = entry;
        }
        return byId;
    }
}
