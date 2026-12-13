using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.MapEdit;

public enum ChangeKind
{
    None,
    Modified,
    Added,
}

public sealed record EditNpc(string Key, int PointId, int X, int Y, int Type, int Facing, int BaseType, string Name, string SpriteFile, string TalkTable, string MessageTable)
{
    public bool ThirdEyeOnly => ThirdEye.IsNpcType(Type);
}

public sealed record EditPoint(string Key, int Id, int Type, int Param, int X, int Y);

public sealed record EditRegion(string Key, int Id, int Type, int Param, int X1, int Y1, int X2, int Y2);

public sealed record EditArtObject(string Key, int Layer, string LayerName, string Name, int X, int Y);

public sealed record EditSpawnRow(string Key, int MonsterId, string Name, string SpriteFile, double Ratio, int Average, int Maximum, string TimeTable, int Region, string Table);

public sealed record EditState(
    ImmutableList<EditNpc> Npcs,
    ImmutableList<EditPoint> Points,
    ImmutableList<EditRegion> Regions,
    ImmutableList<EditSpawnRow> Spawns,
    ImmutableDictionary<int, byte> Cells,
    int NextKey)
{
    public ImmutableList<EditArtObject> Art { get; init; } = [];

    public ImmutableDictionary<(int Layer, int Index), uint> TileCells { get; init; } = ImmutableDictionary<(int Layer, int Index), uint>.Empty;

    public const string AddedPrefix = "added:";

    public static EditState FromDocument(MapDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var geometry = document.Geometry;
        var npcPoints = new HashSet<int>(document.Npcs.Select(npc => npc.PointId));
        var regions = geometry.Regions.Select(region => new EditRegion(RegionKey(region), region.Id, region.Type, region.Param, region.X1, region.Y1, region.X2, region.Y2)).ToList();
        var points = geometry.Points
            .Where(point => !(point.Type == MapPointTypes.Npc && npcPoints.Contains(point.Id)))
            .Select(point => new EditPoint(PointKey(point), point.Id, point.Type, point.Param, point.X, point.Y))
            .ToList();
        var npcs = document.Npcs
            .Select(npc => new EditNpc("npc:" + npc.PointId, npc.PointId, npc.X, npc.Y, npc.Type, geometry.Points.FirstOrDefault(point => point.Type == MapPointTypes.Npc && point.Id == npc.PointId).Param, 0, npc.Name, npc.SpriteFile, npc.TalkTable, npc.MessageTable))
            .ToList();
        var spawns = document.Spawns
            .Select((row, index) => new EditSpawnRow($"row:{index}", row.MonsterId, row.Name, row.SpriteFile, row.Ratio, row.Average, row.Maximum, row.TimeTable, row.Region, row.Table))
            .ToList();
        return new EditState(
            Unique(npcs, item => item.Key, (item, key) => item with { Key = key }),
            Unique(points, item => item.Key, (item, key) => item with { Key = key }),
            Unique(regions, item => item.Key, (item, key) => item with { Key = key }),
            spawns.ToImmutableList(),
            ImmutableDictionary<int, byte>.Empty,
            1);
    }

    public static string RegionKey(ZoneRegion region) => $"region:{region.Type}:{region.Id}:{region.X1}:{region.Y1}";

    public static string PointKey(ZonePoint point) => $"point:{point.Type}:{point.Id}:{point.X}:{point.Y}";

    public EditState WithNewKey(out string key)
    {
        key = AddedPrefix + NextKey.ToString(CultureInfo.InvariantCulture);
        return this with { NextKey = NextKey + 1 };
    }

    public static bool IsAdded(string key) => key.StartsWith(AddedPrefix, StringComparison.Ordinal);

    public string Fingerprint()
    {
        var builder = new StringBuilder();
        foreach (var npc in Npcs) builder.Append(CultureInfo.InvariantCulture, $"N|{npc.Key}|{npc.PointId}|{npc.X}|{npc.Y}|{npc.Type}|{npc.Facing}|{npc.BaseType}|{npc.Name}|{npc.TalkTable}|{npc.MessageTable}\n");
        foreach (var point in Points) builder.Append(CultureInfo.InvariantCulture, $"P|{point.Key}|{point.Id}|{point.Type}|{point.Param}|{point.X}|{point.Y}\n");
        foreach (var region in Regions) builder.Append(CultureInfo.InvariantCulture, $"R|{region.Key}|{region.Id}|{region.Type}|{region.Param}|{region.X1}|{region.Y1}|{region.X2}|{region.Y2}\n");
        foreach (var spawn in Spawns) builder.Append(CultureInfo.InvariantCulture, $"S|{spawn.Key}|{spawn.MonsterId}|{spawn.Ratio.ToString("R", CultureInfo.InvariantCulture)}|{spawn.Average}|{spawn.Maximum}|{spawn.TimeTable}|{spawn.Region}|{spawn.Table}\n");
        foreach (var art in Art) builder.Append(CultureInfo.InvariantCulture, $"A|{art.Key}|{art.Layer}|{art.Name}|{art.X}|{art.Y}\n");
        foreach (var cell in Cells.OrderBy(pair => pair.Key)) builder.Append(CultureInfo.InvariantCulture, $"C|{cell.Key}|{cell.Value}\n");
        foreach (var tile in TileCells.OrderBy(pair => pair.Key.Layer).ThenBy(pair => pair.Key.Index)) builder.Append(CultureInfo.InvariantCulture, $"T|{tile.Key.Layer}|{tile.Key.Index}|{tile.Value}\n");
        builder.Append(CultureInfo.InvariantCulture, $"K|{NextKey}");
        return builder.ToString();
    }

    private static ImmutableList<T> Unique<T>(List<T> items, Func<T, string> key, Func<T, string, T> rekey)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new List<T>(items.Count);
        foreach (var item in items)
        {
            var name = key(item);
            if (seen.TryGetValue(name, out var count))
            {
                seen[name] = count + 1;
                result.Add(rekey(item, name + "#" + (count + 1).ToString(CultureInfo.InvariantCulture)));
            }
            else
            {
                seen[name] = 1;
                result.Add(item);
            }
        }

        return result.ToImmutableList();
    }
}
