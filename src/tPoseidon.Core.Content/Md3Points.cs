using System.Globalization;
using tPoseidon.Core.Common;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Content;

public static class Md3Points
{
    private const string MapTable = "MapInfoEx";
    private const string MapFileColumn = "FileName";

    public static Func<int, int, bool> Resolver(string mapFolder, ContentBase data)
    {
        ArgumentException.ThrowIfNullOrEmpty(mapFolder);
        ArgumentNullException.ThrowIfNull(data);
        var files = MapFiles(data);
        var cache = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
        return (mapId, pointId) =>
        {
            if (!files.TryGetValue(mapId, out var file) || file.Length == 0) return false;
            if (!cache.TryGetValue(file, out var ids))
            {
                ids = [];
                if (Md3MapReader.ReadMap(ClientFiles.Combine(mapFolder, file)) is { } map)
                {
                    foreach (var point in map.Points.Where(point => point.Type == MapPointTypes.Npc)) ids.Add(point.Id);
                }

                foreach (var gap in OriginalPointGaps.All.Where(gap => OriginalPointGaps.Matches(gap, file, MapPointTypes.Npc, gap.PointId))) ids.Add(gap.PointId);
                cache[file] = ids;
            }

            return ids.Contains(pointId);
        };
    }

    private static Dictionary<int, string> MapFiles(ContentBase data)
    {
        var files = new Dictionary<int, string>();
        if (!data.Store.TryFind(MapTable, out var table)) return files;
        data.Store.ForEachRow(table, row =>
        {
            if (row.TryGetValue("ID", out var id) && int.TryParse(id.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var map) && row.TryGetValue(MapFileColumn, out var file))
            {
                files[map] = file.Trim();
            }
        });
        return files;
    }
}
