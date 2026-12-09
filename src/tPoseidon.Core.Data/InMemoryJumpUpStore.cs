namespace tPoseidon.Core.Data;

public sealed class InMemoryJumpUpStore : IJumpUpStore
{
    private readonly object _gate = new();
    private readonly Dictionary<ulong, (uint AccountId, int Level)> _characters = new();
    private readonly Dictionary<ulong, (uint AccountId, int LevelBefore, int TmLevelBefore)> _records = new();

    public void AddCharacter(ulong characterId, uint accountId, int level)
    {
        lock (_gate) _characters[characterId] = (accountId, level);
    }

    public IReadOnlyDictionary<ulong, (uint AccountId, int LevelBefore, int TmLevelBefore)> Records
    {
        get { lock (_gate) return new Dictionary<ulong, (uint, int, int)>(_records); }
    }

    public JumpUpStatus? StatusOf(ulong characterId)
    {
        lock (_gate)
        {
            if (!_characters.TryGetValue(characterId, out var self)) return null;
            var highest = _characters.Values.Where(known => known.AccountId == self.AccountId).Max(known => known.Level);
            return new JumpUpStatus(_records.Values.Any(record => record.AccountId == self.AccountId), highest);
        }
    }

    public bool Record(ulong characterId, int levelBefore, int tmLevelBefore)
    {
        lock (_gate)
        {
            if (!_characters.TryGetValue(characterId, out var self)) return false;
            if (_records.Values.Any(record => record.AccountId == self.AccountId)) return false;
            _records[characterId] = (self.AccountId, levelBefore, tmLevelBefore);
            return true;
        }
    }
}
