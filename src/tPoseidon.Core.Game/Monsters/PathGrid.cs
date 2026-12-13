using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Monsters;

public enum PathMoverKind : byte
{
    Monster,
    Player,
    Pet,
    Guardian,
}

public readonly record struct PathKey(PathMoverKind Kind, int Id);

public sealed class PathGrid
{
    public const int Layers = ZoneGeometry.PathLayers;
    public const int LargestClass = Layers - 1;

    private readonly Dictionary<int, int>[] _counts;
    private readonly Dictionary<PathKey, PathInfo> _movers = new();

    public PathGrid(ZoneGeometry geometry, bool instanceZone)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        Geometry = geometry;
        InstanceZone = instanceZone;
        _counts = new Dictionary<int, int>[Layers];
        for (var layer = 0; layer < Layers; layer++) _counts[layer] = new Dictionary<int, int>();
    }

    public ZoneGeometry Geometry { get; }

    public bool InstanceZone { get; }

    public object Gate { get; } = new();

    public int MoverCount
    {
        get
        {
            lock (Gate) return _movers.Count;
        }
    }

    public static int ClassOf(int column) => Math.Clamp(column, 0, LargestClass);

    public PathInfo Mover(PathKey key, int sizeClass, int layer)
    {
        sizeClass = ClassOf(sizeClass);
        layer = ClassOf(layer);
        lock (Gate)
        {
            if (!_movers.TryGetValue(key, out var info))
            {
                info = new PathInfo(this, key, sizeClass, layer);
                _movers[key] = info;
                return info;
            }
            if (info.SizeClass != sizeClass || info.Layer != layer)
            {
                info.Release();
                info = new PathInfo(this, key, sizeClass, layer);
                _movers[key] = info;
            }
            return info;
        }
    }

    public void Drop(PathKey key)
    {
        lock (Gate)
        {
            if (!_movers.Remove(key, out var info)) return;
            info.Release();
        }
    }

    public void DropExcept(PathMoverKind kind, IReadOnlySet<int> live)
    {
        ArgumentNullException.ThrowIfNull(live);
        lock (Gate)
        {
            List<PathKey>? gone = null;
            foreach (var key in _movers.Keys)
            {
                if (key.Kind == kind && !live.Contains(key.Id)) (gone ??= []).Add(key);
            }
            if (gone is null) return;
            foreach (var key in gone) Drop(key);
        }
    }

    public int Reservations(int layer, int cellX, int cellY)
    {
        lock (Gate)
        {
            if (!Geometry.ContainsCell(cellX, cellY)) return 0;
            return _counts[layer].TryGetValue(cellY * Geometry.CellsX + cellX, out var count) ? count : 0;
        }
    }

    public byte ValueAt(int layer, int cellX, int cellY)
    {
        lock (Gate)
        {
            var index = cellY * Geometry.CellsX + cellX;
            if (Geometry.BlockedLayer(layer)[index]) return 1;
            return _counts[layer].ContainsKey(index) ? (byte)2 : (byte)0;
        }
    }

    internal bool IsReserved(int layer, int index) => _counts[layer].ContainsKey(index);

    public static (int Below, int Above) Footprint(int moverClass, int layerClass)
    {
        var mover = moverClass + 1;
        var layer = layerClass + 1;
        var moverOdd = mover % 2 == 1;
        var layerOdd = layer % 2 == 1;
        if (moverOdd == layerOdd)
        {
            var half = (mover - 2 + layer) / 2;
            return (half, half);
        }
        var shifted = (mover - 3 + layer) / 2;
        return moverOdd ? (shifted + 1, shifted) : (shifted, shifted + 1);
    }

    internal void Mark(int cellX, int cellY, int sizeClass, int delta)
    {
        var width = Geometry.CellsX;
        var total = width * Geometry.CellsY;
        var centre = cellY * width + cellX;
        if (centre < 0 || centre >= total) return;
        for (var layer = 0; layer < Layers; layer++)
        {
            var (below, above) = Footprint(sizeClass, layer);
            var blocked = Geometry.BlockedLayer(layer);
            var counts = _counts[layer];
            for (var offsetY = -below; offsetY <= above; offsetY++)
            {
                for (var offsetX = -below; offsetX <= above; offsetX++)
                {
                    var index = centre + offsetX + width * offsetY;
                    if (index < 0 || index >= total || blocked[index]) continue;
                    if (delta > 0)
                    {
                        counts[index] = counts.TryGetValue(index, out var held) ? held + 1 : 1;
                    }
                    else if (counts.TryGetValue(index, out var current))
                    {
                        if (current <= 1) counts.Remove(index);
                        else counts[index] = current - 1;
                    }
                }
            }
        }
    }
}

public sealed class PathInfo
{
    private bool _reserved;
    private int _cellX;
    private int _cellY;
    private int _sizeClass;

    internal PathInfo(PathGrid grid, PathKey key, int sizeClass, int layer)
    {
        Grid = grid;
        Key = key;
        SizeClass = sizeClass;
        Layer = layer;
        AllowReservedDestination = grid.InstanceZone;
    }

    public PathGrid Grid { get; }

    public PathKey Key { get; }

    public int SizeClass { get; }

    public int Layer { get; }

    public bool Observer { get; set; }

    public bool AllowReservedDestination { get; set; }

    public bool IgnoreReservedBlock { get; set; }

    public bool IsReserved
    {
        get
        {
            lock (Grid.Gate) return _reserved;
        }
    }

    public (int X, int Y)? ReservedCell
    {
        get
        {
            lock (Grid.Gate) return _reserved ? (_cellX, _cellY) : null;
        }
    }

    internal void Release()
    {
        if (!_reserved) return;
        _reserved = false;
        if (Grid.IsReserved(0, _cellY * Grid.Geometry.CellsX + _cellX)) Grid.Mark(_cellX, _cellY, _sizeClass, -1);
    }

    public void ReleaseReservation()
    {
        lock (Grid.Gate) Release();
    }

    internal void Reserve(int cellX, int cellY)
    {
        Release();
        var geometry = Grid.Geometry;
        if (!geometry.ContainsCell(cellX, cellY)) return;
        if (geometry.BlockedLayer(0)[cellY * geometry.CellsX + cellX]) return;
        Grid.Mark(cellX, cellY, SizeClass, 1);
        _cellX = cellX;
        _cellY = cellY;
        _sizeClass = SizeClass;
        _reserved = true;
    }

    public void ReserveAt(int x, int y)
    {
        lock (Grid.Gate) Reserve(ZoneGeometry.CellOf(x), ZoneGeometry.CellOf(y));
    }

    internal TResult? Move<TResult>(int fromX, int fromY, int toX, int toY, Func<PathCells, TResult?> find, Func<TResult, (int X, int Y)> destination)
        where TResult : class
    {
        lock (Grid.Gate)
        {
            var fromCellX = ZoneGeometry.CellOf(fromX);
            var fromCellY = ZoneGeometry.CellOf(fromY);
            if (fromCellX == ZoneGeometry.CellOf(toX) && fromCellY == ZoneGeometry.CellOf(toY)) return find(PathCells.Of(this));
            Release();
            var result = find(PathCells.Of(this));
            if (result is null)
            {
                Reserve(fromCellX, fromCellY);
                return null;
            }
            var (endX, endY) = destination(result);
            Reserve(ZoneGeometry.CellOf(endX), ZoneGeometry.CellOf(endY));
            return result;
        }
    }
}
