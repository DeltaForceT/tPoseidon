using System.Collections.Immutable;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.MapEdit;

public sealed record EditResult(bool Accepted, EditRefusal? Refusal, string? Key);

public sealed class MapEditSession
{
    private readonly MapDocument _original;
    private readonly IMapDataSource _source;
    private readonly List<(IEditCommand Command, EditState Before)> _undo = [];
    private readonly List<(IEditCommand Command, EditState Before)> _redo = [];
    private readonly HashSet<int> _mapIds;
    private EditState _committed;
    private EditState _current;
    private MapDocument? _projection;
    private EditState? _projectionFor;
    private ImmutableDictionary<int, byte>? _cacheKey;
    private byte[]? _cacheCells;

    public MapEditSession(MapDocument original, IMapDataSource source)
    {
        _original = original ?? throw new ArgumentNullException(nameof(original));
        _source = source ?? throw new ArgumentNullException(nameof(source));
        Baseline = EditState.FromDocument(original);
        _committed = Baseline;
        _current = Baseline;
        _mapIds = source.Maps.Select(map => map.Id).ToHashSet();
    }

    public event Action? Changed;

    public MapEditSession Snapshot()
    {
        var copy = new MapEditSession(_original, _source);
        copy._committed = _committed;
        copy._current = _committed;
        copy.Tiles = Tiles;
        return copy;
    }

    public EditState Baseline { get; }

    public void Resume(EditState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        _undo.Clear();
        _redo.Clear();
        _committed = state;
        Set(state, true);
    }

    public TileGrid? Tiles { get; private set; }

    public void UseTiles(TileGrid? tiles) => Tiles = tiles;

    public EditState State => _current;

    public MapDocument Original => _original;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public int CollisionVersion { get; private set; }

    public EditRefusal? LastRefusal { get; private set; }

    public ZoneGeometry Geometry => Document.Geometry;

    public MapDocument Document
    {
        get
        {
            if (_projection is not null && ReferenceEquals(_projectionFor, _current)) return _projection;
            var geometry = ProjectGeometry();
            _projection = new MapDocument
            {
                Map = _original.Map,
                Geometry = geometry,
                Npcs = _current.Npcs.Select(npc => new NpcPlacement(npc.PointId, npc.X, npc.Y, npc.Type, npc.Name, npc.SpriteFile, npc.TalkTable, npc.MessageTable)).ToList(),
                Spawns = _current.Spawns.Select(row => new SpawnEntry(row.MonsterId, row.Name, row.SpriteFile, row.Ratio, row.Average, row.Maximum, row.TimeTable, row.Region, row.Table)).ToList(),
                ConfigFile = _original.ConfigFile,
                MapNames = _original.MapNames,
            };
            _projectionFor = _current;
            return _projection;
        }
    }

    public EditContext Context() => new(_current, Baseline, Document.Geometry, id => Character(id), FreeShadowTypes(), _mapIds) { Tiles = Tiles };

    public EditContext ContextFor(EditState state) => new(state, Baseline, ProjectGeometryFor(state), id => Character(id), FreeShadowTypes(), _mapIds) { Tiles = Tiles };

    public string TableOfMonsters => _original.Map.MonsterTable;

    public ChangeKind ChangeOf(string key)
    {
        if (EditState.IsAdded(key)) return ChangeKind.Added;
        var before = FindBaseline(key);
        var now = Find(_current, key);
        return before is null || now is null || Equals(before, now) ? ChangeKind.None : ChangeKind.Modified;
    }

    public int ChangeCount => Summary().Total;

    public EditSummary Summary()
    {
        var added = 0;
        var modified = 0;
        var removed = 0;
        foreach (var npc in _current.Npcs) Count(npc.Key, ref added, ref modified);
        foreach (var point in _current.Points) Count(point.Key, ref added, ref modified);
        foreach (var region in _current.Regions) Count(region.Key, ref added, ref modified);
        added += _current.Art.Count;
        removed += Baseline.Npcs.Count(npc => _current.Npcs.All(item => item.Key != npc.Key));
        removed += Baseline.Points.Count(point => _current.Points.All(item => item.Key != point.Key));
        removed += Baseline.Regions.Count(region => _current.Regions.All(item => item.Key != region.Key));
        var cells = _current.Cells.Count(pair => pair.Value != _original.Geometry.CellAttributes[pair.Key]);
        return new EditSummary(added, modified, removed, cells) { Tiles = _current.TileCells.Count };
    }

    public EditResult Execute(IEditCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var context = Context();
        if (command.Check(context) is { } refusal)
        {
            LastRefusal = refusal;
            Changed?.Invoke();
            return new EditResult(false, refusal, null);
        }

        var before = _committed;
        var next = Run(command, context);
        _undo.Add((command, before));
        _redo.Clear();
        _committed = next;
        Set(next, command is PaintCellsCommand);
        LastRefusal = null;
        Changed?.Invoke();
        return new EditResult(true, null, CreatedKey(command, before));
    }

    public EditRefusal? Preview(IEditCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var context = ContextFor(_committed);
        if (command.Check(context) is { } refusal)
        {
            LastRefusal = refusal;
            Changed?.Invoke();
            return refusal;
        }

        Set(Run(command, context), command is PaintCellsCommand);
        LastRefusal = null;
        Changed?.Invoke();
        return null;
    }

    public void CancelPreview()
    {
        if (ReferenceEquals(_current, _committed)) return;
        Set(_committed, true);
        Changed?.Invoke();
    }

    public EditResult CommitPreview(IEditCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        Set(_committed, true);
        return Execute(command);
    }

    public bool Undo()
    {
        if (_undo.Count == 0) return false;
        var (command, before) = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add((command, _committed));
        _committed = before;
        Set(before, true);
        LastRefusal = null;
        Changed?.Invoke();
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0) return false;
        var (command, _) = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        var context = ContextFor(_committed);
        var next = Run(command, context);
        _undo.Add((command, _committed));
        _committed = next;
        Set(next, true);
        LastRefusal = null;
        Changed?.Invoke();
        return true;
    }

    public void ClearRefusal()
    {
        if (LastRefusal is null) return;
        LastRefusal = null;
        Changed?.Invoke();
    }

    public EditNpc? NpcOf(string key) => _current.Npcs.FirstOrDefault(npc => npc.Key == key);

    public EditPoint? PointOf(string key) => _current.Points.FirstOrDefault(point => point.Key == key);

    public EditRegion? RegionOf(string key) => _current.Regions.FirstOrDefault(region => region.Key == key);

    public EditSpawnRow? SpawnOf(EditRegion region) => _current.Spawns.FirstOrDefault(row => row.Region == region.Id);

    public static string? CreatedKey(IEditCommand command, EditState before) => command switch
    {
        AddNpcCommand or AddPointCommand or AddRegionCommand => EditState.AddedPrefix + before.NextKey,
        AddSpawnCommand => EditState.AddedPrefix + before.NextKey,
        _ => null,
    };

    private static EditState Run(IEditCommand command, EditContext context) => command switch
    {
        SetNpcCommand set => set.ApplyIn(context),
        SetSpawnCommand set => set.ApplyIn(context),
        PaintCellsCommand paint => paint.ApplyIn(context),
        PaintTilesCommand tiles => tiles.ApplyIn(context),
        _ => command.Apply(context.State),
    };

    private void Count(string key, ref int added, ref int modified)
    {
        switch (ChangeOf(key))
        {
            case ChangeKind.Added:
                added++;
                break;
            case ChangeKind.Modified:
                modified++;
                break;
        }
    }

    private object? FindBaseline(string key) => Find(Baseline, key);

    private static object? Find(EditState state, string key) =>
        (object?)state.Npcs.FirstOrDefault(item => item.Key == key)
        ?? (object?)state.Points.FirstOrDefault(item => item.Key == key)
        ?? state.Regions.FirstOrDefault(item => item.Key == key);

    private void Set(EditState state, bool cellsMayHaveChanged)
    {
        if (cellsMayHaveChanged || !ReferenceEquals(state.Cells, _current.Cells)) CollisionVersion++;
        _current = state;
    }

    private CharacterEntry? Character(int id) => _source.Npcs.Concat(_source.Monsters).FirstOrDefault(entry => entry.Id == id);

    private IReadOnlyList<int> FreeShadowTypes() => _source.FreeShadowNpcTypes;

    private ZoneGeometry ProjectGeometry() => ProjectGeometryFor(_current);

    private byte[] CellsFor(EditState state)
    {
        var baseCells = _original.Geometry.CellAttributes;
        if (state.Cells.Count == 0) return baseCells;
        if (ReferenceEquals(_cacheKey, state.Cells) && _cacheCells is not null) return _cacheCells;
        var cells = (byte[])baseCells.Clone();
        foreach (var (index, value) in state.Cells) cells[index] = value;
        _cacheKey = state.Cells;
        _cacheCells = cells;
        return cells;
    }

    private ZoneGeometry ProjectGeometryFor(EditState state)
    {
        var baseGeometry = _original.Geometry;
        return new ZoneGeometry
        {
            MinX = baseGeometry.MinX,
            MinY = baseGeometry.MinY,
            MaxX = baseGeometry.MaxX,
            MaxY = baseGeometry.MaxY,
            CellsX = baseGeometry.CellsX,
            CellsY = baseGeometry.CellsY,
            CellAttributes = CellsFor(state),
            Regions = state.Regions.Select(region => new ZoneRegion(region.Id, region.Type, region.Param, region.X1, region.Y1, region.X2, region.Y2)).ToList(),
            Points = state.Points.Select(point => new ZonePoint(point.Id, point.Type, point.Param, point.X, point.Y))
                .Concat(state.Npcs.Select(npc => new ZonePoint(npc.PointId, MapPointTypes.Npc, npc.Facing, npc.X, npc.Y)))
                .ToList(),
            GroundTypes = baseGeometry.GroundTypes,
            SecondaryCells = baseGeometry.SecondaryCells,
            Heights = baseGeometry.Heights,
        };
    }
}

public sealed record EditSummary(int Added, int Modified, int Removed, int Cells)
{
    public int Tiles { get; init; }

    public int Total => Added + Modified + Removed + Cells + Tiles;
}
