using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using tPoseidon.Core.Content;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.MapArt;
using JsonNode = System.Text.Json.Nodes.JsonNode;

namespace tPoseidon.Core.MapEdit;

public sealed record PackGate(int Layer, string LayerName, string SpriteName, GateDonor? Donor = null);

public sealed record PackLayer(int Index, string Name);

public sealed record PackBuildOptions(string PackId, string PackName, string Author, string ContentFolder, PackGate? Gate, ContentBase? Base, Func<string, bool>? MapFileExists)
{
    public PackLayer? Layer { get; init; }

    public int Version { get; init; } = 1;
}

public sealed record PackProblem(string? ObjectKey, bool IsError, string Text);

public sealed record PackSaveResult(string? PackFile, IReadOnlyList<PackProblem> Problems, int RowCount, int PointCount, int RegionCount, int CellCount, int GateCount)
{
    public int Errors => Problems.Count(problem => problem.IsError);

    public int Warnings => Problems.Count(problem => !problem.IsError);

    public bool Accepted => PackFile is not null && Errors == 0;
}

public static class MapPackBuilder
{
    public const string AttributeFormat = "tposeidon-md3-attribute-diff";
    public const string LayerFormat = "tposeidon-lyr-object-diff";
    public const string TileFormat = "tposeidon-lyr-tile-diff";
    public const string NewMapFormat = "tposeidon-new-map";
    public const string PointFormat = "tposeidon-md3-point-diff";
    public const string MapTable = "MapInfoEx";
    public const string RecipeVersion = "1";

    public static string PackIdOf(MapListEntry map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return "map-edit-" + map.MapFile.ToLowerInvariant().Replace('_', '-');
    }

    public static PackSaveResult Save(MapEditSession session, IMapDataSource source, PackBuildOptions options)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        var problems = new List<PackProblem>();
        var map = session.Original.Map;
        var state = session.State;
        var baseline = session.Baseline;
        var claims = new SortedDictionary<string, SortedSet<long>>(StringComparer.Ordinal);
        var tables = new SortedDictionary<string, JsonArray>(StringComparer.Ordinal);
        var rowLike = new JsonObject();
        var geometry = new JsonObject();
        var geometryPoints = new List<(JsonObject Point, string? Owner)>();
        var geometryRegions = new List<JsonObject>();
        var removed = new SortedSet<int>();
        var rowOwners = new Dictionary<(string Table, string Key), string>();
        var pointOwners = new Dictionary<(int Id, int Type), string>();
        var regionOwners = new Dictionary<(int Id, int Type), string>();
        var lastPointId = Math.Max(EditIds.NextPointId(baseline), EditIds.NextPointId(state)) - 1;
        var isNew = map.Origin is not null;
        var newMapRow = isNew ? AddNewMapRow(map, claims, tables, rowLike) : null;

        void Claim(string table, long key)
        {
            if (!claims.TryGetValue(table, out var set)) claims[table] = set = [];
            set.Add(key);
        }

        void Row(string table, string key, long number, JsonObject row, string owner)
        {
            if (!tables.TryGetValue(table, out var rows)) tables[table] = rows = [];
            rows.Add(row);
            Claim(table, number);
            rowOwners[(table, key)] = owner;
        }

        void AddPoint(EditPoint point, string owner)
        {
            geometryPoints.Add((Point(point.Id, point.Type, point.Param, point.X, point.Y), owner));
            pointOwners[(point.Id, point.Type)] = owner;
        }

        foreach (var npc in state.Npcs)
        {
            var before = baseline.Npcs.FirstOrDefault(item => item.Key == npc.Key);
            var added = before is null;
            if (!added && Equals(before, npc)) continue;
            var retype = !added && before!.Type != npc.Type;
            var pointId = npc.PointId;
            if (added || retype)
            {
                if (map.NpcTable.Length == 0)
                {
                    problems.Add(new PackProblem(npc.Key, true, Loc.T(MapStr.ProblemNoNpcTable)));
                    continue;
                }

                if (retype) pointId = ++lastPointId;
                var row = new JsonObject { ["PosId"] = pointId, ["Type"] = npc.Type, ["MsgTable"] = retype ? npc.MessageTable : npc.MessageTable };
                Row(map.NpcTable, pointId.ToString(CultureInfo.InvariantCulture), pointId, row, npc.Key);
                if (retype) removed.Add(npc.PointId);
                if (options.Base is { } contentBase && npc.ThirdEyeOnly && npc.BaseType != 0 && !contentBase.KeyValues("CharacterInfo", "ID").Contains(npc.Type.ToString(CultureInfo.InvariantCulture)))
                {
                    var cloneKey = npc.Type.ToString(CultureInfo.InvariantCulture);
                    if (!rowOwners.ContainsKey(("CharacterInfo", cloneKey)))
                    {
                        Row("CharacterInfo", cloneKey, npc.Type, new JsonObject { ["ID"] = npc.Type }, npc.Key);
                        rowLike["CharacterInfo:" + cloneKey] = "CharacterInfo:" + npc.BaseType.ToString(CultureInfo.InvariantCulture);
                    }
                }
            }
            else
            {
                removed.Add(npc.PointId);
            }

            AddPoint(new EditPoint(npc.Key, pointId, MapPointTypes.Npc, npc.Facing, npc.X, npc.Y), npc.Key);
        }

        foreach (var npc in baseline.Npcs.Where(item => state.Npcs.All(now => now.Key != item.Key))) removed.Add(npc.PointId);

        foreach (var point in state.Points)
        {
            var before = baseline.Points.FirstOrDefault(item => item.Key == point.Key);
            if (before is not null && Equals(before, point)) continue;
            if (before is not null) removed.Add(point.Id);
            if (before is not null && before.Id != point.Id) removed.Add(before.Id);
            AddPoint(point, point.Key);
        }

        foreach (var point in baseline.Points.Where(item => state.Points.All(now => now.Key != item.Key))) removed.Add(point.Id);

        foreach (var id in removed)
        {
            foreach (var point in baseline.Points.Where(item => item.Id == id))
            {
                if (state.Points.FirstOrDefault(item => item.Key == point.Key) is { } now && Equals(now, point)) geometryPoints.Add((Point(point.Id, point.Type, point.Param, point.X, point.Y), null));
            }

            foreach (var npc in baseline.Npcs.Where(item => item.PointId == id))
            {
                if (state.Npcs.FirstOrDefault(item => item.Key == npc.Key) is { } now && Equals(now, npc)) geometryPoints.Add((Point(npc.PointId, MapPointTypes.Npc, npc.Facing, npc.X, npc.Y), null));
            }
        }

        var gates = new List<(int X, int Y)>();
        var arrivals = new List<(int Map, JsonObject Point)>();
        foreach (var region in state.Regions.Where(item => EditState.IsAdded(item.Key)))
        {
            geometryRegions.Add(new JsonObject { ["id"] = region.Id, ["type"] = region.Type, ["param"] = region.Param, ["x1"] = region.X1, ["y1"] = region.Y1, ["x2"] = region.X2, ["y2"] = region.Y2 });
            regionOwners[(region.Id, region.Type)] = region.Key;
            if (region.Type == ZoneGeometry.RegionTypePortal)
            {
                if (region.Param == 0) problems.Add(new PackProblem(region.Key, true, Loc.T(MapStr.ProblemPortalDestination)));
                gates.Add(((region.X1 + region.X2) / 2, region.Y2));
                AddArrival(session, source, region, arrivals, problems);
            }
        }

        if (isNew)
        {
            foreach (var region in state.Regions.Where(item => !EditState.IsAdded(item.Key) && item.Type == ZoneGeometry.RegionTypePortal && item.Param != 0)) AddArrival(session, source, region, arrivals, problems);
        }

        foreach (var row in state.Spawns.Where(item => EditState.IsAdded(item.Key)))
        {
            var region = state.Regions.FirstOrDefault(item => item.Type == ZoneGeometry.RegionTypeMonsterMovement && item.Id == row.Region);
            var owner = region?.Key ?? row.Key;
            if (row.Table.Length == 0)
            {
                problems.Add(new PackProblem(owner, true, Loc.T(MapStr.ProblemNoMonsterTable)));
                continue;
            }

            var json = new JsonObject { ["MonsterID"] = row.MonsterId, ["Ratio"] = row.Ratio, ["Avr"] = row.Average, ["Max"] = row.Maximum, ["Region"] = row.Region };
            if (row.TimeTable.Length > 0) json["TimeTable"] = row.TimeTable;
            Row(row.Table, row.MonsterId.ToString(CultureInfo.InvariantCulture), row.MonsterId, json, owner);
        }

        var newMapFiles = new List<JsonObject>();
        if (isNew) newMapFiles.Add(WriteRecipe(Path.Combine(options.ContentFolder, options.PackId, "files"), $"new-map-{map.Id}.json", NewMapRecipeText(map)));
        var cells = new List<(int X, int Y, byte From, byte To)>();
        var original = session.Original.Geometry;
        foreach (var (index, value) in state.Cells.OrderBy(pair => pair.Key))
        {
            var from = original.CellAttributes[index];
            if (from != value) cells.Add((index % original.CellsX, index / original.CellsX, from, value));
        }

        var files = new JsonArray();
        var recipeFolder = Path.Combine(options.ContentFolder, options.PackId, "files");
        var gateCount = 0;
        foreach (var item in newMapFiles) files.Add(item);
        if (cells.Count > 0)
        {
            var text = AttributeRecipe(map, original, cells);
            files.Add(WriteRecipe(recipeFolder, $"md3-attributes-{map.Id}.json", text));
        }

        var layerObjects = new List<(int X, int Y, string Name)>();
        PackLayer? layerRef = options.Layer ?? (options.Gate is { } gateLayer ? new PackLayer(gateLayer.Layer, gateLayer.LayerName) : null);
        if (gates.Count > 0)
        {
            if (options.Gate is { } gate)
            {
                if (gate.Donor is { } donor)
                {
                    files.Add(WriteRecipe(recipeFolder, $"bac-transplant-{map.Id}.json", new BankTransplantRecipe(map.Id, Path.ChangeExtension(map.Md3Name, ".bac"), donor.BankFile, gate.SpriteName).ToJson()));
                    problems.Add(new PackProblem(null, false, Loc.F(MapStr.ProblemGateTransplanted, donor.BankFile)));
                }

                layerObjects.AddRange(gates.Select(item => (item.X, item.Y, gate.SpriteName)));
                layerRef = new PackLayer(gate.Layer, gate.LayerName);
                gateCount = gates.Count;
            }
            else
            {
                foreach (var region in state.Regions.Where(item => EditState.IsAdded(item.Key) && item.Type == ZoneGeometry.RegionTypePortal)) problems.Add(new PackProblem(region.Key, false, Loc.T(MapStr.ProblemNoGateSprite)));
            }
        }

        foreach (var art in state.Art)
        {
            if (layerRef is null)
            {
                problems.Add(new PackProblem(art.Key, true, Loc.T(MapStr.RefuseNoMainLayer)));
                continue;
            }

            if (layerRef.Index != art.Layer) problems.Add(new PackProblem(art.Key, false, Loc.T(MapStr.ProblemArtLayer)));
            layerObjects.Add((art.X, art.Y, art.Name));
        }

        if (layerObjects.Count > 0 && layerRef is not null) files.Add(WriteRecipe(recipeFolder, $"lyr-objects-{map.Id}.json", LayerRecipe(map, layerRef, layerObjects)));

        var tileCount = 0;
        if (session.Tiles is { } tileGrid)
        {
            foreach (var group in state.TileCells.GroupBy(pair => pair.Key.Layer).OrderBy(group => group.Key))
            {
                if (tileGrid.Find(group.Key) is not { } tileLayer) continue;
                var cellsOfLayer = group.OrderBy(pair => pair.Key.Index).Select(pair => (X: pair.Key.Index % tileLayer.TilesX, Y: pair.Key.Index / tileLayer.TilesX, From: tileGrid.Original(group.Key, pair.Key.Index), To: pair.Value)).ToList();
                tileCount += cellsOfLayer.Count;
                files.Add(WriteRecipe(recipeFolder, $"lyr-tiles-{map.Id}-{group.Key}.json", TileRecipe(map, tileLayer, cellsOfLayer)));
            }
        }

        var pointRemove = new List<JsonObject>();
        foreach (var id in removed)
        {
            foreach (var point in baseline.Points.Where(item => item.Id == id)) pointRemove.Add(Point(point.Id, point.Type, point.Param, point.X, point.Y));
            foreach (var npc in baseline.Npcs.Where(item => item.PointId == id)) pointRemove.Add(Point(npc.PointId, MapPointTypes.Npc, npc.Facing, npc.X, npc.Y));
        }

        var pointAdd = geometryPoints.Select(item => item.Point).ToList();
        foreach (var same in pointRemove.ToList())
        {
            var match = pointAdd.FirstOrDefault(item => JsonNode.DeepEquals(item, same));
            if (match is null) continue;
            pointRemove.Remove(same);
            pointAdd.Remove(match);
        }

        if (pointRemove.Count > 0 || pointAdd.Count > 0) files.Add(WriteRecipe(recipeFolder, $"md3-points-{map.Id}.json", PointRecipe(map.Md3Name, pointRemove, pointAdd)));
        foreach (var group in arrivals.GroupBy(item => item.Map))
        {
            if (source.Maps.FirstOrDefault(item => item.Id == group.Key) is { } target) files.Add(WriteRecipe(recipeFolder, $"md3-points-{group.Key}.json", PointRecipe(target.Md3Name, [], group.Select(item => item.Point).ToList())));
        }

        if (geometryPoints.Count > 0 || geometryRegions.Count > 0 || removed.Count > 0 || arrivals.Count > 0)
        {
            var entry = new JsonObject
            {
                ["points"] = new JsonArray(geometryPoints.Select(item => (JsonNode)item.Point).ToArray()),
                ["regions"] = new JsonArray(geometryRegions.Select(item => (JsonNode)item).ToArray()),
                ["removePoints"] = new JsonArray(removed.Select(id => (JsonNode)JsonValue.Create(id)!).ToArray()),
            };
            if (geometryPoints.Count > 0 || geometryRegions.Count > 0 || removed.Count > 0) geometry[map.Id.ToString(CultureInfo.InvariantCulture)] = entry;
            foreach (var group in arrivals.GroupBy(item => item.Map))
            {
                geometry[group.Key.ToString(CultureInfo.InvariantCulture)] = new JsonObject
                {
                    ["points"] = new JsonArray(group.Select(item => (JsonNode)item.Point).ToArray()),
                    ["regions"] = new JsonArray(),
                    ["removePoints"] = new JsonArray(),
                };
            }
        }

        if (newMapRow is not null)
        {
            if (!tables.ContainsKey(map.NpcTable)) newMapRow["NpcTable"] = string.Empty;
            if (!tables.ContainsKey(map.MonsterTable)) newMapRow["MonsterTable"] = string.Empty;
        }

        var summary = tables.Values.Sum(rows => rows.Count) + geometryPoints.Count + geometryRegions.Count + removed.Count + arrivals.Count + cells.Count + gates.Count;
        if (summary == 0 && state.Art.Count == 0 && tileCount == 0 && !isNew)
        {
            problems.Add(new PackProblem(null, false, Loc.T(MapStr.SaveNothing)));
            return new PackSaveResult(null, problems, 0, 0, 0, 0, 0);
        }

        var root = new JsonObject
        {
            ["format"] = PackReader.FormatName,
            ["formatVersion"] = PackReader.SupportedFormatVersion,
            ["id"] = options.PackId,
            ["name"] = options.PackName,
            ["version"] = options.Version,
            ["author"] = options.Author,
            ["description"] = Loc.F(MapStr.PackDescription, map.Display),
            ["claims"] = ClaimsJson(claims),
            ["tables"] = TablesJson(tables),
            ["rowLike"] = rowLike,
            ["geometry"] = geometry,
            ["files"] = files,
        };
        Directory.CreateDirectory(options.ContentFolder);
        var packFile = Path.Combine(options.ContentFolder, options.PackId + PackReader.FileSuffix);
        File.WriteAllText(packFile, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        problems.AddRange(Validate(packFile, source, options, rowOwners, pointOwners, regionOwners, map));
        return new PackSaveResult(packFile, problems, tables.Values.Sum(rows => rows.Count), geometryPoints.Count, geometryRegions.Count, cells.Count, gateCount);
    }

    public static string PointRecipe(string md3Name, IReadOnlyList<JsonObject> remove, IReadOnlyList<JsonObject> add)
    {
        var root = new JsonObject
        {
            ["format"] = PointFormat,
            ["recipeVersion"] = RecipeVersion,
            ["base"] = md3Name,
            ["remove"] = new JsonArray(remove.Select(item => (JsonNode)item.DeepClone()).ToArray()),
            ["add"] = new JsonArray(add.Select(item => (JsonNode)item.DeepClone()).ToArray()),
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    public static string NewMapRecipeText(MapListEntry map)
    {
        var origin = map.Origin ?? throw new InvalidOperationException();
        var root = new JsonObject
        {
            ["format"] = NewMapFormat,
            ["recipeVersion"] = RecipeVersion,
            ["baseName"] = origin.BaseName,
            ["newName"] = map.MapFile,
            ["extensions"] = new JsonArray(origin.Extensions.Select(extension => (JsonNode)JsonValue.Create(extension)!).ToArray()),
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static JsonObject AddNewMapRow(MapListEntry map, SortedDictionary<string, SortedSet<long>> claims, SortedDictionary<string, JsonArray> tables, JsonObject rowLike)
    {
        var origin = map.Origin!;
        var row = new JsonObject
        {
            ["ID"] = map.Id,
            ["Name"] = map.Name,
            ["FileName"] = map.FileName,
            ["NpcTable"] = map.NpcTable,
            ["MonsterTable"] = map.MonsterTable,
            ["BossMonsterTable"] = string.Empty,
            ["ShopTable"] = string.Empty,
            ["SkillShopTable"] = string.Empty,
        };
        if (!tables.TryGetValue(MapTable, out var rows)) tables[MapTable] = rows = [];
        rows.Add(row);
        if (!claims.TryGetValue(MapTable, out var set)) claims[MapTable] = set = [];
        set.Add(map.Id);
        rowLike[MapTable + ":" + map.Id.ToString(CultureInfo.InvariantCulture)] = MapTable + ":" + origin.BaseId.ToString(CultureInfo.InvariantCulture);
        return row;
    }

    public static string AttributeRecipe(MapListEntry map, ZoneGeometry original, IReadOnlyList<(int X, int Y, byte From, byte To)> cells)
    {
        var runs = new JsonArray();
        var ordered = cells.OrderBy(cell => cell.Y).ThenBy(cell => cell.X).ToList();
        for (var i = 0; i < ordered.Count;)
        {
            var first = ordered[i];
            var count = 1;
            while (i + count < ordered.Count && ordered[i + count].Y == first.Y && ordered[i + count].X == first.X + count && ordered[i + count].To == first.To && ordered[i + count].From == first.From) count++;
            runs.Add(new JsonObject { ["x"] = first.X, ["y"] = first.Y, ["count"] = count, ["from"] = first.From, ["to"] = first.To });
            i += count;
        }

        var root = new JsonObject
        {
            ["format"] = AttributeFormat,
            ["recipeVersion"] = RecipeVersion,
            ["mapId"] = map.Id,
            ["base"] = map.Md3Name,
            ["cellsX"] = original.CellsX,
            ["cellsY"] = original.CellsY,
            ["runs"] = runs,
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    public static string TileRecipe(MapListEntry map, TileLayerInfo layer, IReadOnlyList<(int X, int Y, uint From, uint To)> cells)
    {
        var runs = new JsonArray();
        var ordered = cells.OrderBy(cell => cell.Y).ThenBy(cell => cell.X).ToList();
        for (var i = 0; i < ordered.Count;)
        {
            var first = ordered[i];
            var count = 1;
            while (i + count < ordered.Count && ordered[i + count].Y == first.Y && ordered[i + count].X == first.X + count && ordered[i + count].To == first.To && ordered[i + count].From == first.From) count++;
            runs.Add(new JsonObject { ["x"] = first.X, ["y"] = first.Y, ["count"] = count, ["from"] = first.From, ["to"] = first.To });
            i += count;
        }

        var root = new JsonObject
        {
            ["format"] = TileFormat,
            ["recipeVersion"] = RecipeVersion,
            ["mapId"] = map.Id,
            ["base"] = Path.ChangeExtension(map.Md3Name, ".lyr"),
            ["layer"] = layer.Index,
            ["layerName"] = layer.Name,
            ["tilesX"] = layer.TilesX,
            ["tilesY"] = layer.TilesY,
            ["runs"] = runs,
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    public static string LayerRecipe(MapListEntry map, PackLayer layer, IReadOnlyList<(int X, int Y, string Name)> objects)
    {
        var root = new JsonObject
        {
            ["format"] = LayerFormat,
            ["recipeVersion"] = RecipeVersion,
            ["mapId"] = map.Id,
            ["base"] = Path.ChangeExtension(map.Md3Name, ".lyr"),
            ["layer"] = layer.Index,
            ["layerName"] = layer.Name,
            ["objects"] = new JsonArray(objects.Select(item => (JsonNode)new JsonObject { ["x"] = item.X, ["y"] = item.Y, ["name"] = item.Name }).ToArray()),
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static JsonObject Point(int id, int type, int param, int x, int y) => new() { ["id"] = id, ["type"] = type, ["param"] = param, ["x"] = x, ["y"] = y };

    private static void AddArrival(MapEditSession session, IMapDataSource source, EditRegion region, List<(int Map, JsonObject Point)> arrivals, List<PackProblem> problems)
    {
        if (region.Param == 0 || region.Param == session.Original.Map.Id) return;
        MapDocument target;
        try
        {
            target = source.LoadDocument(region.Param);
        }
        catch (MapLoadException)
        {
            problems.Add(new PackProblem(region.Key, true, Loc.F(MapStr.RefuseUnknownMap, region.Param)));
            return;
        }

        var sourceMap = session.Original.Map.Id;
        if (target.Geometry.Points.Any(point => point.Type == ZoneGeometry.PointTypeEntry && point.Param == sourceMap)) return;
        if (arrivals.Any(item => item.Map == region.Param && item.Point["param"]!.GetValue<int>() == sourceMap)) return;
        var anchor = target.Geometry.Points.Where(point => point.Type == ZoneGeometry.PointTypeEntry).Select(point => (ZonePoint?)point).FirstOrDefault()
            ?? target.Geometry.Points.Where(point => point.Type == ZoneGeometry.PointTypeRestart).Select(point => (ZonePoint?)point).FirstOrDefault();
        if (anchor is null)
        {
            problems.Add(new PackProblem(region.Key, false, Loc.F(MapStr.ProblemNoArrival, region.Param)));
            return;
        }

        var id = 1 + target.Geometry.Points.Where(point => point.Type == ZoneGeometry.PointTypeEntry).Select(point => point.Id).DefaultIfEmpty(-1).Max();
        arrivals.Add((region.Param, Point(id, ZoneGeometry.PointTypeEntry, sourceMap, anchor.Value.X, anchor.Value.Y)));
        problems.Add(new PackProblem(region.Key, false, Loc.F(MapStr.ProblemArrivalAdded, region.Param, anchor.Value.X, anchor.Value.Y)));
    }

    private static JsonObject WriteRecipe(string folder, string name, string text)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        var bytes = new UTF8Encoding(false).GetBytes(text);
        File.WriteAllBytes(path, bytes);
        return new JsonObject { ["path"] = "files/" + name, ["size"] = bytes.Length, ["sha256"] = Convert.ToHexString(SHA256.HashData(bytes)) };
    }

    private static JsonObject ClaimsJson(SortedDictionary<string, SortedSet<long>> claims)
    {
        var json = new JsonObject();
        foreach (var (table, keys) in claims)
        {
            var ranges = new JsonArray();
            long? start = null;
            long previous = 0;
            foreach (var key in keys)
            {
                if (start is null) start = previous = key;
                else if (key == previous + 1) previous = key;
                else
                {
                    ranges.Add(new JsonArray(start.Value, previous));
                    start = previous = key;
                }
            }

            if (start is not null) ranges.Add(new JsonArray(start.Value, previous));
            json[table] = ranges;
        }

        return json;
    }

    private static JsonObject TablesJson(SortedDictionary<string, JsonArray> tables)
    {
        var json = new JsonObject();
        foreach (var (name, rows) in tables) json[name] = new JsonObject { ["rows"] = rows };
        return json;
    }

    private static List<PackProblem> Validate(string packFile, IMapDataSource source, PackBuildOptions options, Dictionary<(string Table, string Key), string> rowOwners, Dictionary<(int Id, int Type), string> pointOwners, Dictionary<(int Id, int Type), string> regionOwners, MapListEntry map)
    {
        var found = new List<PackProblem>();
        if (options.Base is null) return found;
        var check = new ContentOptions
        {
            MapFileExists = options.MapFileExists,
            PackFolder = options.ContentFolder,
            PointExists = (mapId, pointId) =>
            {
                try
                {
                    return source.LoadDocument(mapId).Geometry.Points.Any(point => point.Id == pointId && point.Type == MapPointTypes.Npc);
                }
                catch (MapLoadException)
                {
                    return false;
                }
            },
        };
        var others = ContentChecker.FindPackFiles(options.ContentFolder).Where(file => !string.Equals(Path.GetFullPath(file), Path.GetFullPath(packFile), StringComparison.OrdinalIgnoreCase)).ToList();
        var result = ContentChecker.Check([.. others, packFile], options.Base, check);
        foreach (var issue in result.Packs[^1].Issues)
        {
            string? owner = null;
            if (issue.Table is not null && issue.RowKey is not null) rowOwners.TryGetValue((issue.Table, issue.RowKey), out owner);
            if (owner is null && issue.Key == ContentMessages.NpcPointMissing && issue.Args.Count > 0 && int.TryParse(issue.Args[0], NumberStyles.None, CultureInfo.InvariantCulture, out var pos))
            {
                owner = pointOwners.FirstOrDefault(pair => pair.Key.Id == pos && pair.Key.Type == MapPointTypes.Npc).Value;
            }

            if (owner is null && issue.Key is ContentMessages.GeometryPointDuplicate && issue.Args.Count >= 3 && int.TryParse(issue.Args[1], out var pid) && int.TryParse(issue.Args[2], out var ptype)) pointOwners.TryGetValue((pid, ptype), out owner);
            if (owner is null && issue.Key is ContentMessages.GeometryRegionDuplicate or ContentMessages.GeometryRegionShape && issue.Args.Count >= 2 && int.TryParse(issue.Args[0], out var rid))
            {
                owner = regionOwners.FirstOrDefault(pair => pair.Key.Id == rid).Value;
            }

            found.Add(new PackProblem(owner, issue.Severity == IssueSeverity.Error, issue.Message()));
        }

        _ = map;
        return found;
    }
}
