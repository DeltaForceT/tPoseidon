using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Content;

public sealed class PackGeometryOverlay : IMd3MapOverlay
{
    private readonly Dictionary<ushort, Entry> _byMap = [];

    public PackGeometryOverlay(IEnumerable<ContentPack> packs)
    {
        ArgumentNullException.ThrowIfNull(packs);
        foreach (var pack in packs)
        {
            foreach (var geometry in pack.Geometry)
            {
                if (geometry.MapId is < 1 or > ushort.MaxValue) continue;
                var mapId = (ushort)geometry.MapId;
                if (!_byMap.TryGetValue(mapId, out var entry)) _byMap[mapId] = entry = new Entry();
                foreach (var point in geometry.Points) entry.Points.Add(new Md3PointObject(point.Id, point.Type, point.Param, point.X, point.Y, 0));
                foreach (var region in geometry.Regions) entry.Ranges.Add(new Md3RangeObject(region.Type, region.Id, region.Param, region.X1, region.Y1, region.X2, region.Y2, 0));
                foreach (var removed in geometry.RemovePoints) entry.Removed.Add(removed);
                foreach (var removed in geometry.RemoveRegions) entry.RemovedRegions.Add(removed);
            }
        }
    }

    public IReadOnlyList<ushort> MapIds => [.. _byMap.Keys.Order()];

    public int PointCount => _byMap.Values.Sum(entry => entry.Points.Count);

    public int RegionCount => _byMap.Values.Sum(entry => entry.Ranges.Count);

    public bool Covers(ushort mapId) => _byMap.ContainsKey(mapId);

    public IReadOnlyList<Md3PointObject> AddedPoints(ushort mapId) => _byMap.TryGetValue(mapId, out var entry) ? entry.Points : [];

    public Md3Map Apply(ushort mapId, Md3Map? map)
    {
        if (!_byMap.TryGetValue(mapId, out var entry)) return map ?? new Md3Map { MapSizeX = 0, MapSizeY = 0, Ranges = [], Points = [] };
        var points = (map?.Points.Where(point => !entry.Removed.Any(removed => removed.Matches(point.Id, point.Type))) ?? []).Concat(entry.Points).ToList();
        var ranges = (map?.Ranges.Where(range => !entry.RemovedRegions.Contains(range.Id)) ?? []).Concat(entry.Ranges).ToList();
        return new Md3Map
        {
            MapSizeX = map?.MapSizeX ?? 0,
            MapSizeY = map?.MapSizeY ?? 0,
            WalkableLayer = map?.WalkableLayer,
            Ranges = ranges,
            Points = points,
        };
    }

    private sealed class Entry
    {
        public List<Md3PointObject> Points { get; } = [];

        public List<Md3RangeObject> Ranges { get; } = [];

        public List<PackPointRemoval> Removed { get; } = [];

        public HashSet<int> RemovedRegions { get; } = [];
    }
}
