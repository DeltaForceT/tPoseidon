using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.Content;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.MapArt;

namespace tPoseidon.Core.MapEdit;

public sealed record LayerState(int Index, string Name, string Kind, int ObjectCount, bool Visible)
{
    public string Line => Loc.F(MapStr.LayerLine, Index, Name, Kind, ObjectCount);
}

public enum EditTool
{
    Select,
    Block,
    Free,
    Tile,
    PickTile,
}

public sealed record PlacementGhost(LibraryEntry Entry, GhostPlacement Placement, string? Refusal = null)
{
    public string Label => Loc.F(MapStr.GhostLabel, Entry.Name);
}

public sealed class MapEditorModel
{
    private readonly IMapDataSource _source;
    private readonly ConcurrentDictionary<string, SpriteFrame?> _objectFrames = new(StringComparer.Ordinal);
    private readonly List<LayerState> _layers = [];
    private readonly Dictionary<LibraryKind, IReadOnlyList<LibraryEntry>> _library = [];
    private string _mapFilter = string.Empty;
    private string _libraryFilter = string.Empty;
    private LibraryKind _tab = LibraryKind.Npcs;
    private int _loadSerial;
    private ViewTransform _view = ViewTransform.Identity;
    private (double Width, double Height) _viewport;
    private bool _fitted;

    public MapEditorModel(IMapDataSource source)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        Options.Changed += _ => Changed?.Invoke();
        _library[LibraryKind.Npcs] = LibraryCatalog.FromCharacters(LibraryKind.Npcs, source.Npcs);
        _library[LibraryKind.Spawns] = LibraryCatalog.FromCharacters(LibraryKind.Spawns, source.Monsters);
        _library[LibraryKind.Objects] = [];
        _library[LibraryKind.Points] = LibraryCatalog.Points();
        _library[LibraryKind.Tiles] = [];
        StatusText = Loc.T(MapStr.StatusNoMap);
    }

    public event Action? Changed;

    public event Action? ArtChanged;

    public event Action? MapOpened;

    public event Action? LibraryChanged;

    public event Action? MapsChanged;

    public void RefreshCatalog()
    {
        _library[LibraryKind.Npcs] = LibraryCatalog.FromCharacters(LibraryKind.Npcs, _source.Npcs);
        _library[LibraryKind.Spawns] = LibraryCatalog.FromCharacters(LibraryKind.Spawns, _source.Monsters);
        MapsChanged?.Invoke();
        LibraryChanged?.Invoke();
    }

    public event Action? SelectionChanged;

    public event Action? StatusChanged;

    public MapViewOptions Options { get; } = new();

    public IMapDataSource Source => _source;

    public string ConfigFile => _source.ConfigFile;

    public MapListEntry? CurrentMap { get; private set; }

    public MapEditSession? Session { get; private set; }

    public MapDocument? Document => Session?.Document;

    public EditTool Tool { get; private set; }

    public string? Refusal => Session?.LastRefusal?.Text;

    public IReadOnlyDictionary<string, string> Problems { get; private set; } = new Dictionary<string, string>();

    public IReadOnlyList<PackProblem> GeneralProblems { get; private set; } = [];

    public PackSaveResult? LastSave { get; private set; }

    public event Action? EditChanged;

    public MapScene? Scene { get; private set; }

    public MapRenderer? Art { get; private set; }

    public ClientPicture? Overview { get; private set; }

    public string? Notice { get; private set; }

    public string StatusText { get; private set; }

    public IReadOnlyList<LayerState> Layers => _layers;

    public SceneItem? Selected { get; private set; }

    public SceneItem? Hovered { get; private set; }

    public PlacementGhost? Ghost { get; private set; }

    public (int X, int Y)? Cursor { get; private set; }

    public int UnappliedChanges => (Session?.ChangeCount ?? 0) + (NewMapPending ? 1 : 0);

    public bool NewMapPending { get; private set; }

    public ViewTransform View => _view;

    public (double Width, double Height) Viewport => _viewport;

    public int WorldWidth => Art?.Width ?? (Document is null ? 0 : Document.Geometry.MaxX - Document.Geometry.MinX + 1);

    public int WorldHeight => Art?.Height ?? (Document is null ? 0 : Document.Geometry.MaxY - Document.Geometry.MinY + 1);

    public string MapFilter => _mapFilter;

    public string LibraryFilter => _libraryFilter;

    public LibraryKind Tab => _tab;

    public IReadOnlyList<MapListEntry> FilteredMaps
    {
        get
        {
            var needle = _mapFilter.Trim();
            if (needle.Length == 0) return _source.Maps;
            return _source.Maps
                .Where(map => map.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
                    || map.Md3Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
                    || map.Id.ToString(CultureInfo.InvariantCulture).Contains(needle, StringComparison.Ordinal))
                .ToList();
        }
    }

    public IReadOnlyList<LibraryEntry> LibraryEntries
    {
        get
        {
            var entries = _library[_tab];
            if (_tab == LibraryKind.Tiles && TileSetFilter >= 0) entries = entries.Where(entry => entry.PointOrRegionType == TileSetFilter).ToList();
            return LibraryCatalog.Filter(entries, _libraryFilter);
        }
    }

    public int TileSetFilter { get; private set; } = -1;

    public uint TileBrush { get; private set; }

    public bool TileFlipX { get; private set; }

    public bool TileFlipY { get; private set; }

    public int TileLayerIndex { get; private set; } = -1;

    public IReadOnlyList<TileLayerInfo> TileLayers => Art?.TileLayers ?? [];

    public int TileSetCount => Art?.Source.TileSets.Count ?? 0;

    public event Action<(int X, int Y, int Width, int Height)>? TilesPainted;

    public void SetTileSetFilter(int set)
    {
        if (TileSetFilter == set) return;
        TileSetFilter = set;
        LibraryChanged?.Invoke();
    }

    public void SetTileLayer(int layer)
    {
        if (TileLayers.All(item => item.Index != layer) || TileLayerIndex == layer) return;
        TileLayerIndex = layer;
        StatusChanged?.Invoke();
        Changed?.Invoke();
        EditChanged?.Invoke();
    }

    public void SetTileBrush(uint cell)
    {
        var (set, index, flipX, flipY) = TileGrid.Split(cell);
        TileFlipX = flipX;
        TileFlipY = flipY;
        TileBrush = TileGrid.Compose(set, index, flipX, flipY);
        StatusChanged?.Invoke();
        Changed?.Invoke();
        EditChanged?.Invoke();
    }

    public void SelectTile(LibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var (set, index, _, _) = TileGrid.Split((uint)entry.Id);
        TileBrush = TileGrid.Compose(set, index, TileFlipX, TileFlipY);
        SetTool(EditTool.Tile);
        StatusChanged?.Invoke();
        Changed?.Invoke();
        EditChanged?.Invoke();
    }

    public void SetTileFlip(bool flipX, bool flipY)
    {
        TileFlipX = flipX;
        TileFlipY = flipY;
        var (set, index, _, _) = TileGrid.Split(TileBrush);
        TileBrush = TileGrid.Compose(set, index, flipX, flipY);
        StatusChanged?.Invoke();
        Changed?.Invoke();
        EditChanged?.Invoke();
    }

    public ClientPicture? TilePicture(uint cell)
    {
        if (Art is not { } art) return null;
        var rgba = new byte[TileSet.TileUnits * 4];
        art.RenderTileCell(cell, rgba);
        return new ClientPicture(TileSet.TileSide, TileSet.TileSide, rgba);
    }

    private ImmutableDictionary<(int Layer, int Index), uint>? _appliedTiles;

    private void SyncTiles()
    {
        if (Art is not { } art || Session is null) return;
        var next = Session.State.TileCells;
        if (ReferenceEquals(next, _appliedTiles)) return;
        var previous = _appliedTiles;
        _appliedTiles = next;
        art.SetTileOverlay(next);
        var changed = new List<(int Layer, int Index)>();
        foreach (var (key, value) in next)
        {
            if (previous is null || !previous.TryGetValue(key, out var old) || old != value) changed.Add(key);
        }

        if (previous is not null)
        {
            foreach (var key in previous.Keys)
            {
                if (!next.ContainsKey(key)) changed.Add(key);
            }
        }

        if (changed.Count == 0) return;
        var layers = art.TileLayers;
        int? left = null;
        int top = 0;
        int right = 0;
        int bottom = 0;
        foreach (var (layer, index) in changed)
        {
            var info = layers.FirstOrDefault(item => item.Index == layer);
            if (info is null) continue;
            var x = index % info.TilesX * TileSet.TileSide;
            var y = index / info.TilesX * TileSet.TileSide;
            if (left is null)
            {
                left = x;
                top = y;
                right = x + TileSet.TileSide;
                bottom = y + TileSet.TileSide;
                continue;
            }

            left = Math.Min(left.Value, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x + TileSet.TileSide);
            bottom = Math.Max(bottom, y + TileSet.TileSide);
        }

        if (left is { } l) TilesPainted?.Invoke((l, top, right - l, bottom - top));
    }

    private readonly HashSet<(int X, int Y)> _tileStroke = [];
    private (int X, int Y)? _lastTileCell;

    private static (int X, int Y) TileCellOf(double worldX, double worldY) => ((int)Math.Floor(worldX / TileSet.TileSide), (int)Math.Floor(worldY / TileSet.TileSide));

    private void PaintTileAt(double worldX, double worldY)
    {
        var (cx, cy) = TileCellOf(worldX, worldY);
        var layer = Art?.TileLayers.FirstOrDefault(item => item.Index == TileLayerIndex);
        var added = false;
        var from = _lastTileCell ?? (cx, cy);
        var steps = Math.Max(Math.Abs(cx - from.X), Math.Abs(cy - from.Y));
        for (var step = 0; step <= steps; step++)
        {
            var x = steps == 0 ? cx : from.X + (int)Math.Round((cx - from.X) * (double)step / steps);
            var y = steps == 0 ? cy : from.Y + (int)Math.Round((cy - from.Y) * (double)step / steps);
            if (layer is not null && x >= 0 && y >= 0 && x < layer.TilesX && y < layer.TilesY && _tileStroke.Add((x, y))) added = true;
        }

        _lastTileCell = (cx, cy);
        if (layer is null)
        {
            Session!.Preview(new PaintTilesCommand(TileLayerIndex, [(cx, cy)], TileBrush));
            return;
        }

        if (added) Session!.Preview(new PaintTilesCommand(TileLayerIndex, _tileStroke.ToList(), TileBrush));
    }

    private void PickTileAt(double worldX, double worldY)
    {
        if (Art is not { } art) return;
        var layer = art.TileLayers.FirstOrDefault(item => item.Index == TileLayerIndex);
        if (layer is null) return;
        var (cx, cy) = TileCellOf(worldX, worldY);
        if (cx < 0 || cy < 0 || cx >= layer.TilesX || cy >= layer.TilesY) return;
        var cell = art.CellAt(layer.Index, cy * layer.TilesX + cx);
        var (set, index, flipX, flipY) = TileGrid.Split(cell);
        TileFlipX = flipX;
        TileFlipY = flipY;
        TileBrush = TileGrid.Compose(set, index, flipX, flipY);
        SetTool(EditTool.Tile);
        StatusChanged?.Invoke();
        Changed?.Invoke();
        EditChanged?.Invoke();
    }

    public int LibraryTotal => _library[_tab].Count;

    public ulong LayerMask
    {
        get
        {
            ulong mask = 0;
            foreach (var layer in _layers)
            {
                if (layer.Visible && layer.Index < 64) mask |= 1UL << layer.Index;
            }

            return mask;
        }
    }

    public Func<int, bool> LayerVisible => LayerVisibleFor(LayerMask);

    public static Func<int, bool> LayerVisibleFor(ulong mask) => index => index < 64 && (mask & (1UL << index)) != 0;

    public void SetMapFilter(string text)
    {
        _mapFilter = text ?? string.Empty;
        LibraryChanged?.Invoke();
    }

    public void SetLibraryFilter(string text)
    {
        _libraryFilter = text ?? string.Empty;
        LibraryChanged?.Invoke();
    }

    public void SetTab(LibraryKind tab)
    {
        if (_tab == tab) return;
        _tab = tab;
        LibraryChanged?.Invoke();
    }

    public IReadOnlyList<EditRefusal> CheckNewMap(MapListEntry baseMap, int id, string name, string stem) => NewMapRules.Check(_source, baseMap, id, name, stem);

    public async Task<MapListEntry?> CreateNewMapAsync(MapListEntry baseMap, int id, string name, string stem)
    {
        ArgumentNullException.ThrowIfNull(baseMap);
        var entry = _source.PlanNewMap(new NewMapRequest(baseMap, id, name.Trim(), stem));
        if (entry is null) return null;
        MapsChanged?.Invoke();
        await OpenMapAsync(entry.Id).ConfigureAwait(true);
        NewMapPending = CurrentMap?.Id == entry.Id;
        StatusChanged?.Invoke();
        EditChanged?.Invoke();
        return entry;
    }

    public async Task OpenMapAsync(int mapId)
    {
        var serial = Interlocked.Increment(ref _loadSerial);
        var entry = _source.Maps.FirstOrDefault(map => map.Id == mapId);
        StatusText = Loc.F(MapStr.StatusLoading, entry?.Display ?? mapId.ToString(CultureInfo.InvariantCulture));
        StatusChanged?.Invoke();
        try
        {
            var (document, art, overview) = await Task.Run(() => LoadAll(mapId)).ConfigureAwait(true);
            if (serial != _loadSerial) return;
            Apply(document, art, overview);
        }
        catch (MapLoadException ex)
        {
            if (serial != _loadSerial) return;
            StatusText = Loc.F(MapStr.StatusLoadFailed, entry?.Display ?? mapId.ToString(CultureInfo.InvariantCulture), ex.Message);
            StatusChanged?.Invoke();
        }
    }

    public void OpenMap(int mapId)
    {
        Interlocked.Increment(ref _loadSerial);
        var (document, art, overview) = LoadAll(mapId);
        Apply(document, art, overview);
    }

    public void SetViewport(double width, double height)
    {
        _viewport = (width, height);
        if (!_fitted && Document is not null && width > 0 && height > 0) FitToView();
    }

    public void FitToView()
    {
        _fitted = true;
        var zone = Document?.Geometry;
        var width = zone is null ? WorldWidth : zone.MaxX - zone.MinX + 1;
        var height = zone is null ? WorldHeight : zone.MaxY - zone.MinY + 1;
        var fitted = ViewTransform.Fit(width, height, _viewport.Width, _viewport.Height);
        _view = zone is null ? fitted : fitted with { OriginX = fitted.OriginX + zone.MinX, OriginY = fitted.OriginY + zone.MinY };
        Changed?.Invoke();
        StatusChanged?.Invoke();
    }

    public void CentreOn(double worldX, double worldY)
    {
        _fitted = true;
        _view = new ViewTransform(_view.Zoom, worldX - _viewport.Width / 2 / _view.Zoom, worldY - _viewport.Height / 2 / _view.Zoom);
        Changed?.Invoke();
        StatusChanged?.Invoke();
    }

    public void ActualSize()
    {
        var centreX = _view.ToWorldX(_viewport.Width / 2);
        var centreY = _view.ToWorldY(_viewport.Height / 2);
        _view = new ViewTransform(1, centreX - _viewport.Width / 2, centreY - _viewport.Height / 2);
        Changed?.Invoke();
        StatusChanged?.Invoke();
    }

    public void ZoomBy(double factor, double screenX, double screenY)
    {
        _fitted = true;
        _view = _view.ZoomAt(screenX, screenY, factor);
        Changed?.Invoke();
        StatusChanged?.Invoke();
    }

    public void Pan(double screenDeltaX, double screenDeltaY)
    {
        _fitted = true;
        _view = _view.PanBy(screenDeltaX, screenDeltaY);
        Changed?.Invoke();
    }

    public void SetLayerVisible(int index, bool visible)
    {
        var at = _layers.FindIndex(layer => layer.Index == index);
        if (at < 0 || _layers[at].Visible == visible) return;
        _layers[at] = _layers[at] with { Visible = visible };
        ArtChanged?.Invoke();
        Changed?.Invoke();
    }

    public bool IsVisible(SceneItem item) => Options.Shows(item);

    public SceneItem? HitTest(double worldX, double worldY, Func<SceneItem, BoxI?>? spriteBox = null) =>
        Scene?.HitTest(worldX, worldY, _view.Zoom, IsVisible, spriteBox);

    public void Select(SceneItem? item)
    {
        if (ReferenceEquals(Selected, item)) return;
        Selected = item;
        SelectionChanged?.Invoke();
        Changed?.Invoke();
    }

    public void SelectKey(string? key) => Select(key is null ? null : Scene?.Find(key));

    public void HoverAt(double screenX, double screenY, Func<SceneItem, BoxI?>? spriteBox = null)
    {
        var worldX = _view.ToWorldX(screenX);
        var worldY = _view.ToWorldY(screenY);
        Cursor = ((int)Math.Floor(worldX), (int)Math.Floor(worldY));
        var hit = HitTest(worldX, worldY, spriteBox);
        Hovered = hit;
        if (Ghost is { } ghost) Ghost = WithRefusal(ghost with { Placement = Snap(worldX, worldY) });
        StatusChanged?.Invoke();
        Changed?.Invoke();
    }

    public void HoverLeft()
    {
        Cursor = null;
        Hovered = null;
        StatusChanged?.Invoke();
        Changed?.Invoke();
    }

    public void BeginPlacement(LibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Ghost = WithRefusal(new PlacementGhost(entry, Cursor is { } c ? Snap(c.X, c.Y) : new GhostPlacement(0, 0, ZoneGeometry.CentreOf(0), ZoneGeometry.CentreOf(0), true)));
        Changed?.Invoke();
    }

    public void MovePlacement(double screenX, double screenY)
    {
        if (Ghost is null) return;
        var worldX = _view.ToWorldX(screenX);
        var worldY = _view.ToWorldY(screenY);
        Cursor = ((int)Math.Floor(worldX), (int)Math.Floor(worldY));
        Ghost = WithRefusal(Ghost with { Placement = Snap(worldX, worldY) });
        StatusChanged?.Invoke();
        Changed?.Invoke();
    }

    public void ClearPlacement()
    {
        if (Ghost is null) return;
        Ghost = null;
        StatusChanged?.Invoke();
        Changed?.Invoke();
    }

    public LibraryEntry? FindEntry(string key) =>
        _library.Values.SelectMany(entries => entries).FirstOrDefault(entry => string.Equals(entry.Key, key, StringComparison.Ordinal));

    public SpriteFrame? SpriteOf(SceneItem item)
    {
        if (item.SpriteFile.Length == 0) return null;
        if (item.SpriteFile.StartsWith(MapScene.ArtPrefix, StringComparison.Ordinal)) return ArtFrame(item.SpriteFile[MapScene.ArtPrefix.Length..]);
        return _source.LoadSprite(item.SpriteFile);
    }

    public SpriteFrame? ArtFrame(string name)
    {
        if (Art is not { } art) return null;
        return _objectFrames.GetOrAdd(name, key => art.Source.Sprites.Find(key) is { } animation ? art.Source.Sprites.Compose(animation) : null);
    }

    public PackLayer? MainLayer()
    {
        if (Art is not { } art) return null;
        var index = -1;
        for (var i = 0; i < art.Source.Layers.Count; i++)
        {
            if (art.Source.Layers[i].Kind == (int)LayerKind.Main) index = i;
        }

        return index < 0 ? null : new PackLayer(index, art.Source.Layers[index].Name);
    }

    public SpriteFrame? Thumbnail(LibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Kind == LibraryKind.Objects)
        {
            if (Art is not { } art) return null;
            return _objectFrames.GetOrAdd(entry.AnimationName, name => art.Source.Sprites.Find(name) is { } animation ? art.Source.Sprites.Compose(animation) : null);
        }

        return entry.SpriteFile.Length == 0 ? null : _source.LoadSprite(entry.SpriteFile);
    }

    public string StatusLine()
    {
        var parts = new List<string> { Loc.F(MapStr.StatusConfig, _source.ConfigFile) };
        if (CurrentMap is not null)
        {
            parts.Add(Loc.F(MapStr.StatusMap, CurrentMap.Id));
            parts.Add(Loc.F(MapStr.StatusZoom, Math.Round(_view.Zoom * 100).ToString(CultureInfo.InvariantCulture)));
        }

        if (Cursor is { } c)
        {
            parts.Add(Loc.F(MapStr.StatusCursor, c.X, c.Y));
            var cellX = ZoneGeometry.CellOf(c.X);
            var cellY = ZoneGeometry.CellOf(c.Y);
            var cell = Loc.F(MapStr.StatusCell, cellX, cellY);
            if (Document is { } document && document.Geometry.ContainsCell(cellX, cellY) && document.Geometry.IsBlocked(cellX, cellY)) cell += " " + Loc.T(MapStr.StatusBlocked);
            parts.Add(cell);
        }

        if (Tool == EditTool.Tile)
        {
            var (brushSet, brushIndex, _, _) = TileGrid.Split(TileBrush);
            parts.Add(Loc.F(MapStr.StatusTileBrush, brushSet, brushIndex));
        }

        if (Ghost is { } ghost)
        {
            parts.Add(ghost.Placement.Blocked ? ghost.Refusal ?? Loc.T(MapStr.GhostBlocked) : Loc.F(MapStr.StatusGhost, ghost.Placement.CellX, ghost.Placement.CellY));
        }

        if (CurrentMap is { IsNew: true }) parts.Add(Loc.T(MapStr.NewMapStartOnly));
        if (UnappliedChanges > 0) parts.Add(Loc.F(MapStr.StatusUnapplied, UnappliedChanges));
        if (LastSave is { PackFile: { } packFile } save) parts.Add(Loc.F(MapStr.SaveDone, Path.GetFileName(packFile), save.Errors, save.Warnings));
        if (Refusal is { } refusal && Ghost?.Refusal != refusal) parts.Insert(0, refusal);
        if (CurrentMap is null) parts.Add(StatusText);
        return string.Join("    ", parts);
    }

    private MapScene BuildScene() => MapScene.Build(Session!.Document, Session.State, Session.ChangeOf, Problems);

    private void OnSessionChanged()
    {
        var selectedKey = Selected?.Key;
        SyncTiles();
        Scene = BuildScene();
        Selected = selectedKey is null ? null : Scene.Find(selectedKey);
        Hovered = Hovered is null ? null : Scene.Find(Hovered.Key);
        if (Ghost is { } ghost2) Ghost = WithRefusal(ghost2 with { Placement = Snap(ghost2.Placement.X, ghost2.Placement.Y) });
        EditChanged?.Invoke();
        StatusChanged?.Invoke();
        Changed?.Invoke();
        if (selectedKey is not null && Selected is null) SelectionChanged?.Invoke();
    }

    public void SetTool(EditTool tool)
    {
        if (Tool == tool) return;
        Tool = tool;
        if (tool != EditTool.Select) ClearPlacement();
        StatusChanged?.Invoke();
        Changed?.Invoke();
        EditChanged?.Invoke();
    }

    public EditResult Edit(IEditCommand command)
    {
        if (Session is null) return new EditResult(false, new EditRefusal(MapStr.RefuseMissing), null);
        return Session.Execute(command);
    }

    public bool Undo() => Session?.Undo() ?? false;

    public bool Redo() => Session?.Redo() ?? false;

    public EditResult DeleteSelected()
    {
        if (Selected is not { } item || Session is null) return new EditResult(false, null, null);
        var key = item.EditKey.Length > 0 ? item.EditKey : item.Key;
        var result = Session.Execute(new DeleteItemCommand(key, item.Kind == MapObjectKind.Spawn ? MapObjectKind.Region : item.Kind));
        if (result.Accepted) Select(null);
        return result;
    }

    public IEditCommand? CommandFor(LibraryEntry entry, int cellX, int cellY)
    {
        if (CurrentMap is not { } map) return null;
        switch (entry.Kind)
        {
            case LibraryKind.Npcs:
                return new AddNpcCommand(cellX, cellY, entry.Id, entry.Name, entry.SpriteFile, map.NpcTable);
            case LibraryKind.Spawns:
                return new AddSpawnCommand(cellX, cellY, entry.Id, entry.Name, entry.SpriteFile, map.MonsterTable, SpawnCells);
            case LibraryKind.Objects:
                return MainLayer() is { } layer ? new AddArtObjectCommand(cellX, cellY, entry.AnimationName, layer.Index, layer.Name) : null;
            case LibraryKind.Points when entry.Marker == LibraryMarker.Point:
                return new AddPointCommand(cellX, cellY, entry.PointOrRegionType);
            case LibraryKind.Points when entry.PointOrRegionType == ZoneGeometry.RegionTypeMonsterMovement:
                return null;
            case LibraryKind.Points:
                return new AddRegionCommand(cellX, cellY, entry.PointOrRegionType, entry.PointOrRegionType == ZoneGeometry.RegionTypePortal ? PortalCells : SpawnCells);
            default:
                return null;
        }
    }

    public const int SpawnCells = 6;
    public const int PortalCells = 4;

    public EditResult CommitPlacement()
    {
        if (Ghost is not { } ghost || Session is null) return new EditResult(false, null, null);
        var cell = ghost.Placement;
        var command = CommandFor(ghost.Entry, cell.CellX, cell.CellY);
        if (command is null)
        {
            var refusal = new EditRefusal(ghost.Entry.Kind == LibraryKind.Objects ? MapStr.RefuseNoMainLayer : MapStr.RefuseObjects);
            return new EditResult(false, refusal, null);
        }

        var result = Session.Execute(command);
        if (result.Accepted && result.Key is { } key)
        {
            var itemKey = Scene!.Objects.FirstOrDefault(item => item.EditKey == key)?.Key;
            Select(itemKey is null ? null : Scene.Find(itemKey));
        }

        return result;
    }

    private string? _moveKey;
    private int _moveStartX;
    private int _moveStartY;
    private MapObjectKind _moveKind;

    public bool BeginMove(SceneItem item, double worldX, double worldY)
    {
        if (Session is null) return false;
        _moveKey = item.EditKey.Length > 0 ? item.EditKey : item.Key;
        _moveKind = item.Kind == MapObjectKind.Spawn ? MapObjectKind.Region : item.Kind;
        _moveStartX = (int)Math.Floor(worldX / ZoneGeometry.CellSize);
        _moveStartY = (int)Math.Floor(worldY / ZoneGeometry.CellSize);
        return true;
    }

    public bool IsMoving => _moveKey is not null;

    public void UpdateMove(double worldX, double worldY)
    {
        if (_moveKey is null || Session is null) return;
        var cx = (int)Math.Floor(worldX / ZoneGeometry.CellSize);
        var cy = (int)Math.Floor(worldY / ZoneGeometry.CellSize);
        var command = new MoveItemCommand(_moveKey, _moveKind, (cx - _moveStartX) * ZoneGeometry.CellSize, (cy - _moveStartY) * ZoneGeometry.CellSize);
        if (cx == _moveStartX && cy == _moveStartY)
        {
            Session.CancelPreview();
            return;
        }

        if (Session.Preview(command) is not null) Session.CancelPreview();
    }

    public EditResult EndMove(double worldX, double worldY)
    {
        if (_moveKey is null || Session is null) return new EditResult(false, null, null);
        var cx = (int)Math.Floor(worldX / ZoneGeometry.CellSize);
        var cy = (int)Math.Floor(worldY / ZoneGeometry.CellSize);
        var key = _moveKey;
        _moveKey = null;
        var command = new MoveItemCommand(key, _moveKind, (cx - _moveStartX) * ZoneGeometry.CellSize, (cy - _moveStartY) * ZoneGeometry.CellSize);
        if (cx == _moveStartX && cy == _moveStartY)
        {
            Session.CancelPreview();
            return new EditResult(false, null, null);
        }

        Session.CancelPreview();
        return Session.Execute(command);
    }

    private readonly HashSet<(int X, int Y)> _stroke = [];

    public bool BeginStroke(double worldX, double worldY)
    {
        if (Tool == EditTool.Select || Session is null) return false;
        if (Tool == EditTool.PickTile)
        {
            PickTileAt(worldX, worldY);
            return false;
        }

        _stroke.Clear();
        _tileStroke.Clear();
        _lastStrokeCell = null;
        _lastTileCell = null;
        PaintAt(worldX, worldY);
        return true;
    }

    public bool IsPainting => _stroke.Count > 0 || _tileStroke.Count > 0;

    private (int X, int Y)? _lastStrokeCell;

    public void PaintAt(double worldX, double worldY)
    {
        if (Session is null || Tool is EditTool.Select or EditTool.PickTile) return;
        if (Tool == EditTool.Tile)
        {
            PaintTileAt(worldX, worldY);
            return;
        }

        var cx = (int)Math.Floor(worldX / ZoneGeometry.CellSize);
        var cy = (int)Math.Floor(worldY / ZoneGeometry.CellSize);
        var added = false;
        var from = _lastStrokeCell ?? (cx, cy);
        var steps = Math.Max(Math.Abs(cx - from.X), Math.Abs(cy - from.Y));
        for (var step = 0; step <= steps; step++)
        {
            var x = steps == 0 ? cx : from.X + (int)Math.Round((cx - from.X) * (double)step / steps);
            var y = steps == 0 ? cy : from.Y + (int)Math.Round((cy - from.Y) * (double)step / steps);
            if (Session.Original.Geometry.ContainsCell(x, y) && _stroke.Add((x, y))) added = true;
        }

        _lastStrokeCell = (cx, cy);
        if (added) Session.Preview(new PaintCellsCommand(_stroke.ToList(), Tool == EditTool.Block ? ZoneGeometry.CellBlocked : (byte)0));
    }

    public EditResult EndStroke()
    {
        if (Session is not null && Tool == EditTool.Tile)
        {
            var tiles = _tileStroke.ToList();
            _tileStroke.Clear();
            _lastTileCell = null;
            Session.CancelPreview();
            return tiles.Count == 0 ? new EditResult(false, null, null) : Session.Execute(new PaintTilesCommand(TileLayerIndex, tiles, TileBrush));
        }

        if (Session is null || _stroke.Count == 0) return new EditResult(false, null, null);
        var cells = _stroke.ToList();
        _stroke.Clear();
        _lastStrokeCell = null;
        Session.CancelPreview();
        return Session.Execute(new PaintCellsCommand(cells, Tool == EditTool.Block ? ZoneGeometry.CellBlocked : (byte)0));
    }

    public PackGate? FindGate()
    {
        if (Art is not { } art) return null;
        var animation = art.Source.Sprites.Animations.FirstOrDefault(item => item.Name.StartsWith(GateWord, StringComparison.Ordinal));
        var layers = art.Source.Layers;
        var index = -1;
        for (var i = 0; i < layers.Count; i++)
        {
            if (layers[i].Kind == (int)LayerKind.Main) index = i;
        }

        if (index < 0) return null;
        if (animation is not null) return new PackGate(index, layers[index].Name, animation.Name);
        var donor = CurrentMap is { } map ? _source.FindGateDonor(map) : null;
        return donor is null ? null : new PackGate(index, layers[index].Name, donor.Animation, donor);
    }

    public const string GateWord = "\uD3EC\uD0C8";

    public async Task<PackSaveResult> SaveAsync(string contentFolder, string author, Func<ContentBase?> contentBase, Func<string, bool>? mapFileExists)
    {
        if (Session is null || CurrentMap is not { } map) return new PackSaveResult(null, [], 0, 0, 0, 0, 0);
        var snapshot = Session.Snapshot();
        var gate = FindGate();
        var packName = Loc.F(MapStr.PackName, map.Display);
        var packId = MapPackBuilder.PackIdOf(map);
        var result = await Task.Run(() => MapPackBuilder.Save(snapshot, _source, new PackBuildOptions(packId, packName, author, contentFolder, gate, contentBase(), mapFileExists) { Layer = MainLayer() })).ConfigureAwait(true);
        Remember(result, contentFolder, packId, snapshot);
        Apply(result);
        return result;
    }

    public PackSaveResult Save(string contentFolder, string author, ContentBase? contentBase, Func<string, bool>? mapFileExists)
    {
        if (Session is null || CurrentMap is not { } map) return new PackSaveResult(null, [], 0, 0, 0, 0, 0);
        var options = new PackBuildOptions(MapPackBuilder.PackIdOf(map), Loc.F(MapStr.PackName, map.Display), author, contentFolder, FindGate(), contentBase, mapFileExists) { Layer = MainLayer() };
        var snapshot = Session.Snapshot();
        var result = MapPackBuilder.Save(snapshot, _source, options);
        Remember(result, contentFolder, options.PackId, snapshot);
        Apply(result);
        return result;
    }

    public string? SavedEditsFolder { get; set; }

    private static void Remember(PackSaveResult result, string contentFolder, string packId, MapEditSession snapshot)
    {
        if (result.PackFile is { } packFile) MapEditStateFile.Write(contentFolder, packId, packFile, snapshot.Baseline, snapshot.State);
    }

    private void Apply(PackSaveResult result)
    {
        LastSave = result;
        if (result.Accepted)
        {
            NewMapPending = false;
            CatalogHub.Notify(CatalogSources.MapEditor);
        }

        Problems = result.Problems.Where(problem => problem.ObjectKey is not null).GroupBy(problem => problem.ObjectKey!).ToDictionary(group => group.Key, group => string.Join(" ", group.Select(problem => problem.Text)));
        GeneralProblems = result.Problems.Where(problem => problem.ObjectKey is null).ToList();
        Scene = BuildScene();
        Selected = Selected is null ? null : Scene.Find(Selected.Key);
        EditChanged?.Invoke();
        StatusChanged?.Invoke();
        Changed?.Invoke();
    }

    private GhostPlacement Snap(double worldX, double worldY) =>
        Document is { } document ? GridSnap.Snap(document.Geometry, worldX, worldY) : new GhostPlacement(0, 0, 0, 0, true);

    private PlacementGhost WithRefusal(PlacementGhost ghost)
    {
        if (Session is null) return ghost;
        var command = CommandFor(ghost.Entry, ghost.Placement.CellX, ghost.Placement.CellY);
        var refusal = command is null ? new EditRefusal(ghost.Entry.Kind == LibraryKind.Objects ? MapStr.RefuseNoMainLayer : MapStr.RefuseObjects) : command.Check(Session.Context());
        return ghost with { Refusal = refusal?.Text, Placement = ghost.Placement with { Blocked = refusal is not null } };
    }

    private (MapDocument Document, MapRenderer? Art, ClientPicture? Overview) LoadAll(int mapId)
    {
        var document = _source.LoadDocument(mapId);
        var art = _source.LoadArt(document.Map);
        var overview = art is null ? _source.LoadOverview(document.Map) : null;
        return (document, art, overview);
    }

    private void Apply(MapDocument document, MapRenderer? art, ClientPicture? overview)
    {
        CurrentMap = document.Map;
        NewMapPending = false;
        if (Session is { } old) old.Changed -= OnSessionChanged;
        Session = new MapEditSession(document, _source);
        Session.UseTiles(art is null ? null : TileGrid.From(art));
        _appliedTiles = ImmutableDictionary<(int Layer, int Index), uint>.Empty;
        art?.SetTileOverlay(null);
        var tileLayers = art?.TileLayers ?? [];
        TileLayerIndex = tileLayers.FirstOrDefault(item => item.Kind == (int)LayerKind.Tile)?.Index ?? (tileLayers.Count > 0 ? tileLayers[0].Index : -1);
        TileSetFilter = -1;
        TileBrush = 0;
        TileFlipX = false;
        TileFlipY = false;
        Session.Changed += OnSessionChanged;
        Problems = new Dictionary<string, string>();
        GeneralProblems = [];
        LastSave = null;
        Tool = EditTool.Select;
        Scene = BuildScene();
        Art = art;
        Overview = overview;
        if (SavedEditsFolder is { Length: > 0 } folder && MapEditStateFile.Read(folder, MapPackBuilder.PackIdOf(document.Map), Session.Baseline) is { } saved)
        {
            Session.Resume(saved);
            SyncTiles();
            Scene = BuildScene();
        }

        Selected = null;
        Hovered = null;
        Ghost = null;
        _objectFrames.Clear();
        _layers.Clear();
        if (art is not null)
        {
            for (var index = 0; index < art.Source.Layers.Count; index++)
            {
                var layer = art.Source.Layers[index];
                _layers.Add(new LayerState(index, layer.Name, LayerKindName(layer), layer.Objects.Count, layer.Kind != (int)LayerKind.Npc));
            }
        }

        Notice = art is not null ? null : Loc.T(overview is not null ? MapStr.ArtFallback : MapStr.ArtNone);
        _library[LibraryKind.Objects] = LibraryCatalog.Objects(art);
        _library[LibraryKind.Tiles] = LibraryCatalog.Tiles(art);
        StatusText = string.Empty;
        _fitted = false;
        if (_viewport.Width > 0 && _viewport.Height > 0) FitToView();
        MapOpened?.Invoke();
        ArtChanged?.Invoke();
        LibraryChanged?.Invoke();
        SelectionChanged?.Invoke();
        StatusChanged?.Invoke();
        Changed?.Invoke();
    }

    private static string LayerKindName(MapLayer layer)
    {
        if (layer.HasBitmap && layer.Kind == 1) return Loc.T(MapStr.LayerKindPicture);
        return layer.Kind switch
        {
            (int)LayerKind.Npc => Loc.T(MapStr.LayerKindNpc),
            (int)LayerKind.Tile => Loc.T(MapStr.LayerKindTile),
            (int)LayerKind.Ground => Loc.T(MapStr.LayerKindGround),
            (int)LayerKind.Water => Loc.T(MapStr.LayerKindWater),
            (int)LayerKind.Shadow => Loc.T(MapStr.LayerKindShadow),
            (int)LayerKind.Main => Loc.T(MapStr.LayerKindMain),
            _ => Loc.T(MapStr.LayerKindOther),
        };
    }
}
