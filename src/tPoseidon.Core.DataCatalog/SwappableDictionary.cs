using System.Collections;

namespace tPoseidon.Core.DataCatalog;

public sealed class SwappableDictionary<TKey, TValue> : IReadOnlyDictionary<TKey, TValue>
    where TKey : notnull
{
    private IReadOnlyDictionary<TKey, TValue> _current;

    public SwappableDictionary(IReadOnlyDictionary<TKey, TValue> initial)
    {
        ArgumentNullException.ThrowIfNull(initial);
        _current = initial;
    }

    public TValue this[TKey key] => Volatile.Read(ref _current)[key];

    public IEnumerable<TKey> Keys => Volatile.Read(ref _current).Keys;

    public IEnumerable<TValue> Values => Volatile.Read(ref _current).Values;

    public int Count => Volatile.Read(ref _current).Count;

    public bool ContainsKey(TKey key) => Volatile.Read(ref _current).ContainsKey(key);

    public bool TryGetValue(TKey key, out TValue value) => Volatile.Read(ref _current).TryGetValue(key, out value!);

    public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() => Volatile.Read(ref _current).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public void Swap(IReadOnlyDictionary<TKey, TValue> next)
    {
        ArgumentNullException.ThrowIfNull(next);
        Volatile.Write(ref _current, next);
    }
}
