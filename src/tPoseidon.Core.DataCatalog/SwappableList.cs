using System.Collections;

namespace tPoseidon.Core.DataCatalog;

public sealed class SwappableList<T> : IReadOnlyList<T>
{
    private IReadOnlyList<T> _current;

    public SwappableList(IReadOnlyList<T> initial)
    {
        ArgumentNullException.ThrowIfNull(initial);
        _current = initial;
    }

    public T this[int index] => Volatile.Read(ref _current)[index];

    public int Count => Volatile.Read(ref _current).Count;

    public IEnumerator<T> GetEnumerator() => Volatile.Read(ref _current).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public void Swap(IReadOnlyList<T> next)
    {
        ArgumentNullException.ThrowIfNull(next);
        Volatile.Write(ref _current, next);
    }
}
