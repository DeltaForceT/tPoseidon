using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.JumpUp;

public static class JumpUpPlacement
{
    private const int ArrivalPointType = 0;

    public static string SquareMapName => JumpUpTables.SquareTable["NpcTalk_".Length..];

    public static NpcTalkEntry? Entry(IReadOnlyList<NpcTalkEntry> rows, IReadOnlyList<Md3Map> squareMaps)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(squareMaps);
        if (squareMaps.Count == 0) return null;
        var npc = rows.FirstOrDefault(row => row.MsgTable.EndsWith(JumpUpTables.NpcMessageSuffix, StringComparison.Ordinal));
        if (npc is null) return null;
        var used = rows.Where(row => row.MapName == SquareMapName).Select(row => row.PosId).ToHashSet();
        var candidates = squareMaps
            .Select(map => map.Points.Where(point => point.Type == MapPointTypes.Npc).Select(point => point.Id).ToHashSet())
            .Aggregate((left, right) => { left.IntersectWith(right); return left; })
            .Where(id => !used.Contains(id))
            .ToList();
        if (candidates.Count == 0) return null;
        var first = squareMaps[0];
        var arrival = first.Points.FirstOrDefault(point => point.Type == ArrivalPointType);
        var posId = arrival is null
            ? candidates.Min()
            : candidates.OrderBy(id => DistanceSquared(first, id, arrival)).ThenBy(id => id).First();
        return new NpcTalkEntry
        {
            Type = npc.Type,
            PosId = posId,
            MapName = SquareMapName,
            MsgTable = JumpUpTables.DialogTable,
        };
    }

    private static long DistanceSquared(Md3Map map, int pointId, Md3PointObject arrival)
    {
        var point = map.Points.First(candidate => candidate.Type == MapPointTypes.Npc && candidate.Id == pointId);
        long dx = point.X - arrival.X;
        long dy = point.Y - arrival.Y;
        return dx * dx + dy * dy;
    }
}
