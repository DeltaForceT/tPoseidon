using tPoseidon.Core.Common.Indexing;

namespace tPoseidon.Core.LibConfig;

public readonly record struct ZoneRegion(int Id, int Type, int Param, int X1, int Y1, int X2, int Y2);

public readonly record struct ZonePoint(int Id, int Type, int Param, int X, int Y);

public sealed class ZoneGeometry
{
    public const int CellSize = 16;
    public const int CellCentreOffset = 8;

    public const int RegionTypePortal = 1;
    public const int RegionTypeMonsterMovement = 2;
    public const int RegionTypeMonsterAppearance = 9;
    public const int RegionTypeGuildSpawn = 10;

    public const int PointTypeEntry = 1;
    public const int PointTypeRestart = 2;
    public const int PointTypeSpawn = 3;
    public const int PointTypeRegionSpawn = 6;
    public const int PointTypeTeleportArrival = 7;
    public const int PointTypeMissionMonster = 11;
    public const int PointTypeEscortWaypoint = 14;

    public const byte FlatHeight = 5;
    public const byte CellBlocked = 1;
    public const byte CellNoDestination = 3;
    public const byte SecondaryCellLoginExcluded = 1;

    public required int MinX { get; init; }
    public required int MinY { get; init; }
    public required int MaxX { get; init; }
    public required int MaxY { get; init; }
    public required int CellsX { get; init; }
    public required int CellsY { get; init; }
    public required byte[] CellAttributes { get; init; }
    public required IReadOnlyList<ZoneRegion> Regions { get; init; }
    public IReadOnlyList<ZonePoint> Points { get; init; } = Array.Empty<ZonePoint>();
    public byte[] GroundTypes { get; init; } = Array.Empty<byte>();
    public byte[] SecondaryCells { get; init; } = Array.Empty<byte>();
    public byte[] Heights { get; init; } = Array.Empty<byte>();

    public const int PathLayers = 5;

    private readonly CellBits?[] _blockedLayers = new CellBits?[PathLayers];
    private readonly object _layerGate = new();

    public CellBits BlockedLayer(int layer)
    {
        if ((uint)layer >= PathLayers) throw new ArgumentOutOfRangeException(nameof(layer));
        lock (_layerGate)
        {
            return _blockedLayers[layer] ??= BuildBlockedLayer(layer + 1);
        }
    }

    private CellBits BuildBlockedLayer(int size)
    {
        var total = CellAttributes.Length;
        var blocked = new CellBits(total);
        if (size == 1)
        {
            for (var i = 0; i < total; i++) blocked[i] = CellAttributes[i] == CellBlocked;
            return blocked;
        }

        var below = size / 2;
        var above = size % 2 == 0 ? size / 2 - 1 : size / 2;
        for (var cell = 0; cell < total; cell++)
        {
            if (CellAttributes[cell] != CellBlocked) continue;
            for (var offsetY = -below; offsetY <= above; offsetY++)
            {
                for (var offsetX = -below; offsetX <= above; offsetX++)
                {
                    var index = cell + offsetX + CellsX * offsetY;
                    if (index >= 0 && index < total) blocked[index] = true;
                }
            }
        }
        return blocked;
    }

    public bool HasGroundTypes => GroundTypes.Length == CellsX * CellsY && GroundTypes.Length > 0;

    public byte GroundTypeAt(int cellX, int cellY) => GroundTypes[cellY * CellsX + cellX];

    private GroupIndex<int, ZonePoint>? _pointsByType;
    private GroupIndex<(int Type, int Id), ZonePoint>? _pointsByTypeAndId;
    private GroupIndex<int, ZonePoint>? _pointsById;
    private FirstIndex<int, ZoneRegion>? _regionsById;

    public IReadOnlyList<ZonePoint> PointsOfType(int type) =>
        (_pointsByType ??= new GroupIndex<int, ZonePoint>(Points, point => point.Type)).Of(type);

    public IReadOnlyList<ZonePoint> PointsOf(int type, int id) =>
        (_pointsByTypeAndId ??= new GroupIndex<(int, int), ZonePoint>(Points, point => (point.Type, point.Id))).Of((type, id));

    public ZonePoint FirstPointOf(int type, int id)
    {
        var points = PointsOf(type, id);
        return points.Count > 0 ? points[0] : default;
    }

    public IReadOnlyList<ZonePoint> PointsWithId(int id) =>
        (_pointsById ??= new GroupIndex<int, ZonePoint>(Points, point => point.Id)).Of(id);

    public ZoneRegion? RegionOf(int id) =>
        (_regionsById ??= new FirstIndex<int, ZoneRegion>(Regions, region => region.Id)).TryGet(id, out var region) ? region : null;

    public static int CellOf(int worldCoordinate) => worldCoordinate / CellSize;

    public static int CentreOf(int cell) => cell * CellSize + CellCentreOffset;

    public bool ContainsCell(int cellX, int cellY)
        => (uint)cellX < (uint)CellsX && (uint)cellY < (uint)CellsY;

    public bool HasHeights => Heights.Length == CellsX * CellsY && Heights.Length > 0;

    public byte HeightAtPosition(int x, int y)
    {
        if (!HasHeights) return FlatHeight;
        var cellX = Math.Clamp(x / CellSize, 0, CellsX - 1);
        var cellY = Math.Clamp(y / CellSize, 0, CellsY - 1);
        return Heights[cellY * CellsX + cellX];
    }

    public byte AttributeAt(int cellX, int cellY) => CellAttributes[cellY * CellsX + cellX];

    public byte SecondaryCellAtPosition(int x, int y)
    {
        var cellX = CellOf(x);
        var cellY = CellOf(y);
        return SecondaryCells.Length == CellsX * CellsY && ContainsCell(cellX, cellY) ? SecondaryCells[cellY * CellsX + cellX] : (byte)0;
    }

    public bool IsLoginExcluded(int cellX, int cellY)
        => SecondaryCells.Length == CellAttributes.Length
            && SecondaryCells[cellY * CellsX + cellX] == SecondaryCellLoginExcluded;

    public bool IsStrictlyInsideRegionOfType(int type, int x, int y)
    {
        foreach (var region in Regions)
        {
            if (region.Type != type) continue;
            if (region.X1 < x && x < region.X2 && region.Y1 < y && y < region.Y2) return true;
        }
        return false;
    }

    public bool IsBlocked(int cellX, int cellY) => AttributeAt(cellX, cellY) == CellBlocked;

    public bool IsFreeDestination(int cellX, int cellY)
    {
        var attribute = AttributeAt(cellX, cellY);
        return attribute != CellBlocked
            && attribute != CellNoDestination;
    }

    public ZoneRegion? FindRegion(int type, int id)
    {
        foreach (var region in Regions)
        {
            if (region.Type == type && region.Id == id) return region;
        }
        return null;
    }

    public ZoneRegion? RegionContaining(int type, int x, int y)
    {
        foreach (var region in Regions)
        {
            if (region.Type != type) continue;
            if (x >= Math.Min(region.X1, region.X2) && x < Math.Max(region.X1, region.X2)
                && y >= Math.Min(region.Y1, region.Y2) && y < Math.Max(region.Y1, region.Y2)) return region;
        }
        return null;
    }

    public int CountRegionsOfType(int type)
    {
        var count = 0;
        foreach (var region in Regions)
        {
            if (region.Type == type) count++;
        }
        return count;
    }

    public bool OverlapsRegionOfType(int type, int x1, int y1, int x2, int y2)
    {
        foreach (var region in Regions)
        {
            if (region.Type != type) continue;
            if (region.X1 < x2 && x1 < region.X2 && region.Y1 < y2 && y1 < region.Y2) return true;
        }
        return false;
    }
}
