using tPoseidon.Core.Common;

namespace tPoseidon.Core.LibConfig;

public static class MapPointTypes
{
    public const int Npc = 4;
    public const int Shop = 5;
    public const int SkillShop = 10;
}

public sealed record OriginalPointGap(string MapFile, int PointType, int PointId, string Detail);

public static class OriginalPointGaps
{
    public static readonly IReadOnlyList<OriginalPointGap> All =
    [
        new("map_sq00_14t.md3", MapPointTypes.SkillShop, 8, "its point 8 is stored with type 0 at 609,575, next to where the NPC stands"),
        new("map_fd28d.md3", MapPointTypes.Npc, 102, "the map file has points 100, 101 and 103 to 110 but no 102"),
    ];

    public static bool Matches(OriginalPointGap gap, string md3FileName, int pointType, int pointId) =>
        gap.PointType == pointType
        && gap.PointId == pointId
        && string.Equals(Path.GetFileName(md3FileName.Replace('\\', '/')), gap.MapFile, StringComparison.OrdinalIgnoreCase);
}

public static class Md3PointCatalog
{
    public static InMemoryNpcPointProvider Load(IEnumerable<MapInfoEntry> maps, string mapDirectory, int pointType)
    {
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentException.ThrowIfNullOrEmpty(mapDirectory);

        var points = new Dictionary<(ushort MapId, ushort PosId), NpcPoint>();
        foreach (var map in maps)
        {
            var fileName = map.Md3FileName.Trim();
            if (fileName.Length == 0) continue;
            if (Md3MapReader.ReadMap(tPoseidon.Core.Common.ClientFiles.Combine(mapDirectory, fileName), map.Id) is { } md3)
            {
                foreach (var point in md3.Points)
                {
                    if (point.Type != pointType || point.Id is < 0 or > ushort.MaxValue) continue;
                    points.TryAdd((map.Id, (ushort)point.Id), NpcPoint.Xy(point.X, point.Y));
                }
            }
            foreach (var gap in OriginalPointGaps.All)
            {
                if (OriginalPointGaps.Matches(gap, fileName, pointType, gap.PointId)) points.TryAdd((map.Id, (ushort)gap.PointId), NpcPoint.Origin());
            }
        }
        return new InMemoryNpcPointProvider(points.Select(entry => (entry.Key, entry.Value)));
    }
}
