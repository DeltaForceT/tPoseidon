using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Game.Monsters;

public interface IMoverSizes
{
    (int OnStop, int OnMove) SizesOf(int characterType);
}

public sealed class CombatInfoMoverSizes : IMoverSizes
{
    private readonly IReadOnlyDictionary<int, CharacterCombatInfo> _infos;

    public CombatInfoMoverSizes(IReadOnlyDictionary<int, CharacterCombatInfo> infos)
    {
        ArgumentNullException.ThrowIfNull(infos);
        _infos = infos;
    }

    public (int OnStop, int OnMove) SizesOf(int characterType) =>
        _infos.TryGetValue(characterType, out var info) ? (info.SizeOnStop, info.SizeOnMove) : (0, 0);
}

public sealed class PathScene
{
    public PathScene(PathGrid grid, IMoverSizes sizes)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(sizes);
        Grid = grid;
        Sizes = sizes;
    }

    public PathGrid Grid { get; }

    public IMoverSizes Sizes { get; }

    public ZoneGeometry Geometry => Grid.Geometry;

    public PathInfo Mover(PathMoverKind kind, int id, int characterType)
    {
        var (onStop, onMove) = Sizes.SizesOf(characterType);
        return Grid.Mover(new PathKey(kind, id), onStop, onMove);
    }
}

public sealed class ScenePaths
{
    private readonly IMoverSizes _sizes;
    private readonly Func<ushort, bool> _isInstanceMap;
    private readonly Dictionary<(ushort MapId, ushort InstanceKey), PathGrid> _grids = new();
    private readonly object _gate = new();

    public ScenePaths(IMoverSizes sizes, Func<ushort, bool> isInstanceMap)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        ArgumentNullException.ThrowIfNull(isInstanceMap);
        _sizes = sizes;
        _isInstanceMap = isInstanceMap;
    }

    public PathScene Of(ushort mapId, ushort instanceKey, ZoneGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        lock (_gate)
        {
            if (!_grids.TryGetValue((mapId, instanceKey), out var grid) || !ReferenceEquals(grid.Geometry, geometry))
            {
                grid = new PathGrid(geometry, _isInstanceMap(mapId));
                _grids[(mapId, instanceKey)] = grid;
            }
            return new PathScene(grid, _sizes);
        }
    }

    public void RemoveEmpty()
    {
        lock (_gate)
        {
            foreach (var scene in _grids.Where(entry => entry.Value.MoverCount == 0).Select(entry => entry.Key).ToList()) _grids.Remove(scene);
        }
    }

    public void DropMover(PathKey key)
    {
        lock (_gate)
        {
            foreach (var grid in _grids.Values) grid.Drop(key);
        }
    }
}
