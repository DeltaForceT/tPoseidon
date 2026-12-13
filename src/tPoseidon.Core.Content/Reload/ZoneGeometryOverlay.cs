using System.Text.Json;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Content;

public sealed record CollisionPatch(ushort MapId, int CellsX, int CellsY, IReadOnlyList<CollisionRun> Runs);

public readonly record struct CollisionRun(int X, int Y, int Count, byte From, byte To);

public static class ZoneGeometryOverlay
{
    public const string AttributeFormat = "tposeidon-md3-attribute-diff";

    public static IReadOnlyList<ushort> CoveredMaps(IReadOnlyList<ContentPack> packs, string contentFolder)
    {
        ArgumentNullException.ThrowIfNull(packs);
        var maps = new SortedSet<int>();
        foreach (var pack in packs)
        {
            foreach (var geometry in pack.Geometry) maps.Add(geometry.MapId);
            foreach (var patch in ReadPatches(pack, contentFolder)) maps.Add(patch.MapId);
        }

        return [.. maps.Where(id => id is >= 1 and <= ushort.MaxValue).Select(id => (ushort)id)];
    }

    public static ZoneGeometry Apply(ZoneGeometry original, ushort mapId, IReadOnlyList<ContentPack> packs, string contentFolder, ICollection<string>? notes = null)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(packs);
        var points = original.Points.ToList();
        var regions = original.Regions.ToList();
        var cells = (byte[])original.CellAttributes.Clone();
        foreach (var pack in packs)
        {
            foreach (var geometry in pack.Geometry.Where(item => item.MapId == mapId))
            {
                if (geometry.RemovePoints.Count > 0)
                {
                    NoteBroadRemovals(geometry, original.Points, pack.Id, mapId, notes);
                    points.RemoveAll(point => geometry.RemovePoints.Any(removed => removed.Matches(point.Id, point.Type)));
                }

                foreach (var point in geometry.Points) points.Add(new ZonePoint(point.Id, point.Type, point.Param, point.X, point.Y));
                foreach (var region in geometry.Regions) regions.Add(new ZoneRegion(region.Id, region.Type, region.Param, region.X1, region.Y1, region.X2, region.Y2));
            }

            foreach (var patch in ReadPatches(pack, contentFolder).Where(item => item.MapId == mapId)) ApplyCells(cells, original.CellsX, original.CellsY, patch, pack.Id, notes);
        }

        return new ZoneGeometry
        {
            MinX = original.MinX,
            MinY = original.MinY,
            MaxX = original.MaxX,
            MaxY = original.MaxY,
            CellsX = original.CellsX,
            CellsY = original.CellsY,
            CellAttributes = cells,
            GroundTypes = original.GroundTypes,
            SecondaryCells = original.SecondaryCells,
            Heights = original.Heights,
            Regions = regions,
            Points = points,
        };
    }

    private static void NoteBroadRemovals(PackMapGeometry geometry, IReadOnlyList<ZonePoint> points, string packId, ushort mapId, ICollection<string>? notes)
    {
        if (notes is null) return;
        foreach (var removal in geometry.RemovePoints.Where(item => item.Type is null))
        {
            var types = points.Where(point => point.Id == removal.Id).Select(point => point.Type).Distinct().Order().ToList();
            if (types.Count < 2) continue;
            notes.Add(ContentMessages.Text(ContentMessages.ReloadBroadRemoval, [packId, removal.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), mapId.ToString(System.Globalization.CultureInfo.InvariantCulture), string.Join(", ", types)]));
        }
    }

    public static IReadOnlyList<CollisionPatch> ReadPatches(ContentPack pack, string contentFolder)
    {
        ArgumentNullException.ThrowIfNull(pack);
        var patches = new List<CollisionPatch>();
        foreach (var file in pack.Files)
        {
            if (!file.Path.StartsWith("files/", StringComparison.Ordinal) || !file.Path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
            var full = Path.Combine(contentFolder, pack.Id, file.Path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) continue;
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllBytes(full));
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format) || format.GetString() is not (AttributeFormat or MapRecipeFormats.MapLook)) continue;
                var runs = new List<CollisionRun>();
                foreach (var run in root.GetProperty("runs").EnumerateArray())
                {
                    runs.Add(new CollisionRun(run.GetProperty("x").GetInt32(), run.GetProperty("y").GetInt32(), run.GetProperty("count").GetInt32(), run.GetProperty("from").GetByte(), run.GetProperty("to").GetByte()));
                }

                patches.Add(new CollisionPatch((ushort)root.GetProperty("mapId").GetInt32(), root.GetProperty("cellsX").GetInt32(), root.GetProperty("cellsY").GetInt32(), runs));
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
            {
                continue;
            }
        }

        return patches;
    }

    private static void ApplyCells(byte[] cells, int cellsX, int cellsY, CollisionPatch patch, string packId, ICollection<string>? notes)
    {
        if (patch.CellsX != cellsX || patch.CellsY != cellsY)
        {
            notes?.Add(ContentMessages.Text(ContentMessages.ReloadCollisionGrid, [packId, patch.MapId.ToString(System.Globalization.CultureInfo.InvariantCulture)]));
            return;
        }

        var skipped = 0;
        foreach (var run in patch.Runs)
        {
            for (var step = 0; step < run.Count; step++)
            {
                var x = run.X + step;
                if (x < 0 || x >= cellsX || run.Y < 0 || run.Y >= cellsY)
                {
                    skipped++;
                    continue;
                }

                var index = run.Y * cellsX + x;
                if (cells[index] != run.From)
                {
                    skipped++;
                    continue;
                }

                cells[index] = run.To;
            }
        }

        if (skipped > 0) notes?.Add(ContentMessages.Text(ContentMessages.ReloadCollisionSkipped, [packId, patch.MapId.ToString(System.Globalization.CultureInfo.InvariantCulture), skipped.ToString(System.Globalization.CultureInfo.InvariantCulture)]));
    }
}
