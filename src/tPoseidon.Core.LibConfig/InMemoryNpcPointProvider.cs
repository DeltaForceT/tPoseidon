using tPoseidon.Core.Common;

namespace tPoseidon.Core.LibConfig;

public sealed class InMemoryNpcPointProvider : INpcPointProvider
{
    private volatile Dictionary<(ushort MapId, ushort PosId), NpcPoint> _points;

    public InMemoryNpcPointProvider(IEnumerable<((ushort MapId, ushort PosId) Key, NpcPoint Point)> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _points = Build(entries);
    }

    public void Replace(InMemoryNpcPointProvider other)
    {
        ArgumentNullException.ThrowIfNull(other);
        _points = other._points;
    }

    private static Dictionary<(ushort MapId, ushort PosId), NpcPoint> Build(IEnumerable<((ushort MapId, ushort PosId) Key, NpcPoint Point)> entries)
    {
        var points = new Dictionary<(ushort, ushort), NpcPoint>();
        foreach (var (key, point) in entries)
        {
            points[key] = point;
        }
        return points;
    }

    public bool TryGet(ushort mapId, ushort posId, out NpcPoint point)
        => _points.TryGetValue((mapId, posId), out point);

        public int Count => _points.Count;

    public IReadOnlyList<ushort> IdsOnMap(ushort mapId) =>
        _points.Keys.Where(key => key.MapId == mapId).Select(key => key.PosId).OrderBy(id => id).ToArray();
}
