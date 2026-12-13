namespace tPoseidon.Core.LibConfig;

public sealed class InMemoryNpcMsgLookup : INpcMsgLookup
{
    private volatile State _state;

    public InMemoryNpcMsgLookup(IEnumerable<NpcMsgEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _state = Build(entries);
    }

    public void Replace(IEnumerable<NpcMsgEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _state = Build(entries);
    }

    public NpcMsgEntry? GetRow(string tableName, int rowNo)
    {
        return _state.ByKey.TryGetValue((KeyOf(tableName), rowNo), out var entry) ? entry : null;
    }

    public int GetRowCount(string tableName)
        => _state.RowCountByTable.TryGetValue(tableName, out var c) ? c : 0;

    public int Count => _state.ByKey.Count;

    private static State Build(IEnumerable<NpcMsgEntry> entries)
    {
        var state = new State();
        foreach (var entry in entries)
        {
            state.ByKey[(KeyOf(entry.TableName), entry.No)] = entry;

            state.RowCountByTable[entry.TableName] =
                state.RowCountByTable.TryGetValue(entry.TableName, out var c) ? c + 1 : 1;
        }
        return state;
    }

    private static string KeyOf(string tableName) => tableName.ToUpperInvariant();

    private sealed class State
    {
        public Dictionary<(string Table, int Row), NpcMsgEntry> ByKey { get; } = new();

        public Dictionary<string, int> RowCountByTable { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
