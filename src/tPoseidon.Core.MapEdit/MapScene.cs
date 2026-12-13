using System.Globalization;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.MapEdit;

public readonly record struct BoxI(int Left, int Top, int Right, int Bottom)
{
    public bool Contains(double x, double y) => x >= Left && x <= Right && y >= Top && y <= Bottom;
}

public sealed class MapScene
{
    public const double PointHitRadiusPixels = 9;
    public const int NpcHitRadius = 14;

    private MapScene(MapDocument document, IReadOnlyList<SceneItem> objects)
    {
        Document = document;
        Objects = objects;
    }

    public MapDocument Document { get; }

    public IReadOnlyList<SceneItem> Objects { get; }

    public static MapScene Build(MapDocument document) => Build(document, EditState.FromDocument(document), _ => ChangeKind.None, null);

    public static MapScene Build(MapDocument document, EditState state, Func<string, ChangeKind> change, IReadOnlyDictionary<string, string>? problems)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(change);
        var objects = new List<SceneItem>();
        var spawnRegions = state.Spawns.GroupBy(spawn => spawn.Region).ToDictionary(group => group.Key, group => group.ToList());
        var usedRegions = new HashSet<int>();

        foreach (var region in state.Regions)
        {
            if (region.Type == ZoneGeometry.RegionTypeMonsterMovement && spawnRegions.TryGetValue(region.Id, out var rows) && usedRegions.Add(region.Id))
            {
                objects.Add(Mark(SpawnObject(document, region, rows), region.Key, change, problems));
            }
            else
            {
                objects.Add(Mark(RegionObject(document, region), region.Key, change, problems));
            }
        }

        foreach (var point in state.Points)
        {
            objects.Add(Mark(PointObject(document, point), point.Key, change, problems));
        }

        foreach (var npc in state.Npcs)
        {
            objects.Add(Mark(NpcObject(document, npc), npc.Key, change, problems));
        }

        foreach (var art in state.Art)
        {
            objects.Add(Mark(ArtObject(document, art), art.Key, change, problems));
        }

        return new MapScene(document, objects);
    }

    public const string ArtPrefix = "art:";

    private static SceneItem ArtObject(MapDocument document, EditArtObject art)
    {
        var properties = Common(document, Loc.T(MapStr.KindArtObject), 0, art.X, art.Y).ToList();
        properties.Add(new(Loc.T(MapStr.PropName), art.Name));
        properties.Add(new(Loc.T(MapStr.PropLayer), art.LayerName));
        return new SceneItem(MapObjectKind.Art, art.Key, 0, 0, art.X, art.Y, art.X, art.Y, Loc.F(MapStr.LabelArtObject, art.Name), ArtPrefix + art.Name, false, properties, null);
    }

    private static SceneItem Mark(SceneItem item, string editKey, Func<string, ChangeKind> change, IReadOnlyDictionary<string, string>? problems) =>
        item with { EditKey = editKey, Change = change(editKey), Problem = problems is not null && problems.TryGetValue(editKey, out var text) ? text : null };

    public IEnumerable<SceneItem> OfKind(MapObjectKind kind) => Objects.Where(item => item.Kind == kind);

    public SceneItem? Find(string key) => Objects.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.Ordinal));

    public static string Tooltip(SceneItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Loc.F(MapStr.TooltipLine, item.Label, item.CentreX, item.CentreY);
    }

    public SceneItem? HitTest(double worldX, double worldY, double zoom, Func<SceneItem, bool> visible, Func<SceneItem, BoxI?>? spriteBox = null)
    {
        ArgumentNullException.ThrowIfNull(visible);
        SceneItem? best = null;
        var bestDistance = double.MaxValue;
        foreach (var item in Objects)
        {
            if (!visible(item)) continue;
            if (item.Kind is MapObjectKind.Npc or MapObjectKind.Art)
            {
                var box = spriteBox?.Invoke(item);
                var distance = Math.Sqrt(Math.Pow(worldX - item.X, 2) + Math.Pow(worldY - item.Y, 2));
                var inside = box is { } b && b.Contains(worldX, worldY);
                if (!inside && distance > NpcHitRadius) continue;
                var score = inside ? distance * 0.5 : distance;
                if (score < bestDistance)
                {
                    best = item;
                    bestDistance = score;
                }
            }
        }

        if (best is not null) return best;
        var radius = PointHitRadiusPixels / Math.Max(zoom, 0.05);
        foreach (var item in Objects)
        {
            if (item.Kind != MapObjectKind.Point || !visible(item)) continue;
            var distance = Math.Sqrt(Math.Pow(worldX - item.X, 2) + Math.Pow(worldY - item.Y, 2));
            if (distance <= radius && distance < bestDistance)
            {
                best = item;
                bestDistance = distance;
            }
        }

        if (best is not null) return best;
        long smallest = long.MaxValue;
        foreach (var item in Objects)
        {
            if (item.Kind is not (MapObjectKind.Region or MapObjectKind.Spawn) || !visible(item)) continue;
            if (worldX < item.X || worldX > item.Right || worldY < item.Y || worldY > item.Bottom) continue;
            var area = (long)(item.Right - item.X) * (item.Bottom - item.Y);
            if (area < smallest)
            {
                best = item;
                smallest = area;
            }
        }

        return best;
    }

    public static string PointTypeName(int type) => type switch
    {
        ZoneGeometry.PointTypeEntry => Loc.T(MapStr.TypePointEntry),
        ZoneGeometry.PointTypeRestart => Loc.T(MapStr.TypePointRestart),
        ZoneGeometry.PointTypeSpawn => Loc.T(MapStr.TypePointSpawn),
        MapPointTypes.Npc => Loc.T(MapStr.TypePointNpc),
        MapPointTypes.Shop => Loc.T(MapStr.TypePointShop),
        MapPointTypes.SkillShop => Loc.T(MapStr.TypePointSkillShop),
        ZoneGeometry.PointTypeRegionSpawn => Loc.T(MapStr.TypePointRegionSpawn),
        ZoneGeometry.PointTypeTeleportArrival => Loc.T(MapStr.TypePointTeleport),
        ZoneGeometry.PointTypeMissionMonster => Loc.T(MapStr.TypePointMission),
        ZoneGeometry.PointTypeEscortWaypoint => Loc.T(MapStr.TypePointEscort),
        _ => Loc.F(MapStr.TypePointOther, type),
    };

    public static string RegionTypeName(int type) => type switch
    {
        ZoneGeometry.RegionTypePortal => Loc.T(MapStr.TypeRegionPortal),
        ZoneGeometry.RegionTypeMonsterMovement => Loc.T(MapStr.TypeRegionMonsterMovement),
        ZoneGeometry.RegionTypeMonsterAppearance => Loc.T(MapStr.TypeRegionMonsterAppearance),
        ZoneGeometry.RegionTypeGuildSpawn => Loc.T(MapStr.TypeRegionGuildSpawn),
        _ => Loc.F(MapStr.TypeRegionOther, type),
    };

    private static string PointLabel(MapDocument document, EditPoint point) => point.Type switch
    {
        ZoneGeometry.PointTypeEntry => Loc.F(MapStr.LabelPointEntry, MapText(document, point.Param)),
        ZoneGeometry.PointTypeRestart => Loc.T(MapStr.LabelPointRestart),
        ZoneGeometry.PointTypeSpawn => Loc.T(MapStr.LabelPointSpawn),
        MapPointTypes.Npc => Loc.T(MapStr.LabelPointNpc),
        MapPointTypes.Shop => Loc.T(MapStr.LabelPointShop),
        MapPointTypes.SkillShop => Loc.T(MapStr.LabelPointSkillShop),
        ZoneGeometry.PointTypeRegionSpawn => Loc.F(MapStr.LabelPointRegionSpawn, point.Id),
        ZoneGeometry.PointTypeTeleportArrival => Loc.T(MapStr.LabelPointTeleport),
        ZoneGeometry.PointTypeMissionMonster => Loc.T(MapStr.LabelPointMission),
        ZoneGeometry.PointTypeEscortWaypoint => Loc.T(MapStr.LabelPointEscort),
        _ => Loc.F(MapStr.LabelPointOther, point.Type),
    };

    public static string? PointHelp(int type) => type switch
    {
        ZoneGeometry.PointTypeEntry => Loc.T(MapStr.HelpPointEntry),
        ZoneGeometry.PointTypeRestart => Loc.T(MapStr.HelpPointRestart),
        ZoneGeometry.PointTypeSpawn => Loc.T(MapStr.HelpPointSpawn),
        MapPointTypes.Npc => Loc.T(MapStr.HelpPointNpc),
        MapPointTypes.Shop or MapPointTypes.SkillShop => Loc.T(MapStr.HelpPointShop),
        ZoneGeometry.PointTypeRegionSpawn => Loc.T(MapStr.HelpPointRegionSpawn),
        ZoneGeometry.PointTypeTeleportArrival => Loc.T(MapStr.HelpPointTeleport),
        ZoneGeometry.PointTypeMissionMonster => Loc.T(MapStr.HelpPointMission),
        ZoneGeometry.PointTypeEscortWaypoint => Loc.T(MapStr.HelpPointEscort),
        _ => null,
    };

    public static string? RegionHelp(int type) => type switch
    {
        ZoneGeometry.RegionTypePortal => Loc.T(MapStr.HelpRegionPortal),
        ZoneGeometry.RegionTypeMonsterMovement => Loc.T(MapStr.HelpRegionMovement),
        _ => null,
    };

    public static string? Help(SceneItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Kind switch
        {
            MapObjectKind.Point => PointHelp(item.Type),
            MapObjectKind.Region => RegionHelp(item.Type),
            _ => null,
        };
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string MapText(MapDocument document, int mapId) =>
        document.MapNames.TryGetValue(mapId, out var name) && name.Length > 0 ? $"#{mapId} {name}" : $"#{mapId}";

    private static MapProperty[] Common(MapDocument document, string kind, int id, int x, int y)
    {
        var cellX = ZoneGeometry.CellOf(x);
        var cellY = ZoneGeometry.CellOf(y);
        return
        [
            new(Loc.T(MapStr.PropKind), kind),
            new(Loc.T(MapStr.PropId), Number(id)),
            new(Loc.T(MapStr.PropMap), MapText(document, document.Map.Id)),
            new(Loc.T(MapStr.PropX), Number(x)),
            new(Loc.T(MapStr.PropY), Number(y)),
            new(Loc.T(MapStr.PropCell), $"{cellX},{cellY}"),
        ];
    }

    private static SceneItem NpcObject(MapDocument document, EditNpc npc)
    {
        var properties = Common(document, Loc.T(MapStr.KindNpc), npc.PointId, npc.X, npc.Y).ToList();
        properties.Add(new(Loc.T(MapStr.PropName), npc.Name));
        properties.Add(new(Loc.T(MapStr.PropNpcType), Number(npc.Type)));
        properties.Add(new(Loc.T(MapStr.PropSprite), npc.SpriteFile));
        properties.Add(new(Loc.T(MapStr.PropTalkTable), npc.TalkTable));
        properties.Add(new(Loc.T(MapStr.PropMessageTable), npc.MessageTable));
        properties.Add(new(Loc.T(MapStr.PropThirdEye), Loc.T(npc.ThirdEyeOnly ? MapStr.Yes : MapStr.No)));
        var selection = new NpcSelection(npc.Type, document.Map.Id, npc.X, npc.Y, npc.PointId, npc.TalkTable, npc.MessageTable, npc.Name, npc.ThirdEyeOnly);
        return new SceneItem(MapObjectKind.Npc, npc.Key, npc.PointId, npc.Type, npc.X, npc.Y, npc.X, npc.Y, Loc.F(MapStr.LabelNpc, npc.Name, npc.PointId), npc.SpriteFile, npc.ThirdEyeOnly, properties, selection);
    }

    private static SceneItem PointObject(MapDocument document, EditPoint point)
    {
        var properties = Common(document, Loc.T(MapStr.KindPoint), point.Id, point.X, point.Y).ToList();
        properties.Add(new(Loc.T(MapStr.PropType), $"{PointTypeName(point.Type)} ({point.Type})"));
        properties.Add(new(Loc.T(MapStr.PropParam), Number(point.Param)));
        return new SceneItem(MapObjectKind.Point, point.Key, point.Id, point.Type, point.X, point.Y, point.X, point.Y, PointLabel(document, point), string.Empty, false, properties, null);
    }

    private static SceneItem RegionObject(MapDocument document, EditRegion region)
    {
        var properties = Common(document, Loc.T(MapStr.KindRegion), region.Id, region.X1, region.Y1).ToList();
        properties.Add(new(Loc.T(MapStr.PropType), $"{RegionTypeName(region.Type)} ({region.Type})"));
        properties.Add(new(Loc.T(MapStr.PropBounds), $"{region.X1},{region.Y1} - {region.X2},{region.Y2}"));
        string label;
        if (region.Type == ZoneGeometry.RegionTypePortal)
        {
            var destination = MapText(document, region.Param);
            properties.Add(new(Loc.T(MapStr.PropDestination), destination));
            label = Loc.F(MapStr.LabelPortal, region.Id, region.Param, document.MapNames.GetValueOrDefault(region.Param, string.Empty)).TrimEnd();
        }
        else
        {
            properties.Add(new(Loc.T(MapStr.PropParam), Number(region.Param)));
            label = Loc.F(MapStr.LabelRegion, region.Id, RegionTypeName(region.Type));
        }

        return new SceneItem(MapObjectKind.Region, region.Key, region.Id, region.Type, region.X1, region.Y1, region.X2, region.Y2, label, string.Empty, false, properties, null);
    }

    private static SceneItem SpawnObject(MapDocument document, EditRegion region, List<EditSpawnRow> rows)
    {
        var properties = Common(document, Loc.T(MapStr.KindSpawn), region.Id, region.X1, region.Y1).ToList();
        properties.Add(new(Loc.T(MapStr.PropBounds), $"{region.X1},{region.Y1} - {region.X2},{region.Y2}"));
        foreach (var row in rows)
        {
            properties.Add(new(Loc.T(MapStr.PropMonsters), $"{row.Name} #{row.MonsterId}"));
            properties.Add(new(Loc.T(MapStr.PropAverage), Number(row.Average)));
            properties.Add(new(Loc.T(MapStr.PropMaximum), Number(row.Maximum)));
            if (row.TimeTable.Length > 0) properties.Add(new(Loc.T(MapStr.PropTimeTable), row.TimeTable));
        }

        var names = string.Join(", ", rows.Select(row => row.Name).Distinct());
        var first = rows.FirstOrDefault(row => row.SpriteFile.Length > 0) ?? rows[0];
        return new SceneItem(MapObjectKind.Spawn, EditIds.SpawnKey(region), region.Id, region.Type, region.X1, region.Y1, region.X2, region.Y2, Loc.F(MapStr.LabelSpawn, region.Id, names), first.SpriteFile, rows.All(row => ThirdEye.IsMonsterType(row.MonsterId)), properties, null);
    }
}
