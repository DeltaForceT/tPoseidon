namespace tPoseidon.Core.LibConfig;

internal sealed class StampCache<T>
{
    private readonly object _lock = new();
    private long _stamp = -1;
    private T? _value;

    public T Get(long stamp, Func<T> build)
    {
        lock (_lock)
        {
            if (_stamp != stamp || _value is null)
            {
                _value = build();
                _stamp = stamp;
            }

            return _value;
        }
    }
}
