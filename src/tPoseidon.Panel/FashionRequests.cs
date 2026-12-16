namespace tPoseidon.Panel;

public static class FashionRequests
{
    private static readonly object Gate = new();

    private static (string Table, int Id)? _pending;

    public static void Request(string table, int id)
    {
        ArgumentException.ThrowIfNullOrEmpty(table);
        lock (Gate)
        {
            _pending = (table, id);
        }
    }

    public static (string Table, int Id)? Take()
    {
        lock (Gate)
        {
            var request = _pending;
            _pending = null;
            return request;
        }
    }
}
