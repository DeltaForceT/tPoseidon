using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Monsters;

public sealed class PathCells
{
    private readonly ZoneGeometry _geometry;
    private readonly PathInfo? _mover;
    private readonly CellBits? _layer;

    private PathCells(ZoneGeometry geometry, PathInfo? mover)
    {
        _geometry = geometry;
        _mover = mover;
        _layer = mover is null || mover.Observer ? null : geometry.BlockedLayer(mover.Layer);
    }

    public static PathCells Of(ZoneGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        return new PathCells(geometry, null);
    }

    public static PathCells Of(PathInfo mover)
    {
        ArgumentNullException.ThrowIfNull(mover);
        return new PathCells(mover.Grid.Geometry, mover);
    }

    public int CellsX => _geometry.CellsX;

    public bool ContainsCell(int cellX, int cellY) => _geometry.ContainsCell(cellX, cellY);

    public bool IsStartBlocked(int cellX, int cellY) => _mover is not { Observer: true } && _geometry.IsBlocked(cellX, cellY);

    public bool IsStartReserved(int cellX, int cellY)
    {
        if (_mover is not { Observer: false } mover || _layer is null) return false;
        return mover.Grid.IsReserved(mover.Layer, cellY * _geometry.CellsX + cellX);
    }

    public bool IsWallAt(int cellX, int cellY)
    {
        if (_mover is null) return _geometry.IsBlocked(cellX, cellY);
        return _layer is { } layer && layer[cellY * _geometry.CellsX + cellX];
    }

    public bool IsBlocked(int cellX, int cellY)
    {
        if (_mover is null) return _geometry.IsBlocked(cellX, cellY);
        if (_layer is not { } layer) return false;
        var index = cellY * _geometry.CellsX + cellX;
        return layer[index] || (!_mover.IgnoreReservedBlock && _mover.Grid.IsReserved(_mover.Layer, index));
    }

    public bool IsFreeDestination(int cellX, int cellY)
    {
        if (_mover is null) return _geometry.IsFreeDestination(cellX, cellY);
        if (_layer is not { } layer) return true;
        var index = cellY * _geometry.CellsX + cellX;
        if (layer[index]) return false;
        if (!_mover.AllowReservedDestination && _mover.Grid.IsReserved(_mover.Layer, index)) return false;
        return _geometry.IsFreeDestination(cellX, cellY);
    }

    public bool IsOpenGround(int cellX, int cellY)
    {
        if (_mover is null) return _geometry.AttributeAt(cellX, cellY) == 0;
        var index = cellY * _geometry.CellsX + cellX;
        return !_geometry.BlockedLayer(_mover.Layer)[index] && !_mover.Grid.IsReserved(_mover.Layer, index);
    }
}
