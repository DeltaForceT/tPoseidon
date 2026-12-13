using System.Collections.Immutable;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.MapEdit;

public sealed record EditRefusal(MapStr Reason, params object[] Arguments)
{
    public string Text => Arguments.Length == 0 ? Loc.T(Reason) : Loc.F(Reason, Arguments);
}

public sealed record EditContext(
    EditState State,
    EditState Baseline,
    ZoneGeometry Geometry,
    Func<int, CharacterEntry?> Character,
    IReadOnlyList<int> FreeShadowTypes,
    ISet<int> MapIds)
{
    public TileGrid? Tiles { get; init; }

    public static bool IsOriginal(string key) => !EditState.IsAdded(key);

    public EditRefusal? CheckCell(int cellX, int cellY, string? ignoreNpc = null)
    {
        if (!Geometry.ContainsCell(cellX, cellY)) return new EditRefusal(MapStr.RefuseOutside);
        if (!Geometry.IsFreeDestination(cellX, cellY)) return new EditRefusal(MapStr.RefuseBlocked, cellX, cellY);
        return null;
    }

    public EditRefusal? CheckNpcCell(int cellX, int cellY, string? ignoreKey = null)
    {
        if (CheckCell(cellX, cellY) is { } refusal) return refusal;
        var other = State.Npcs.FirstOrDefault(npc => npc.Key != ignoreKey && ZoneGeometry.CellOf(npc.X) == cellX && ZoneGeometry.CellOf(npc.Y) == cellY);
        return other is null ? null : new EditRefusal(MapStr.RefuseOccupied, other.Name, other.PointId);
    }
}

public interface IEditCommand
{
    EditRefusal? Check(EditContext context);

    EditState Apply(EditState state);
}

public static class EditIds
{
    public static int NextPointId(EditState state) => 1 + Math.Max(state.Npcs.Select(npc => npc.PointId).DefaultIfEmpty(-1).Max(), state.Points.Select(point => point.Id).DefaultIfEmpty(-1).Max());

    public static int NextRegionId(EditState state, int type) => 1 + state.Regions.Where(region => region.Type == type).Select(region => region.Id).Concat(state.Points.Where(point => type == ZoneGeometry.RegionTypeMonsterMovement && point.Type == ZoneGeometry.PointTypeRegionSpawn).Select(point => point.Id)).Concat(state.Spawns.Select(row => type == ZoneGeometry.RegionTypeMonsterMovement ? row.Region : -1)).DefaultIfEmpty(-1).Max();

    public static string SpawnKey(EditRegion region) => region.Key.StartsWith("region:", StringComparison.Ordinal) ? "spawn:" + region.Key[(region.Key.IndexOf(':', 7) + 1)..] : "spawn:" + region.Key;

    public static bool IsSpawnRegion(EditState state, EditRegion region) => region.Type == ZoneGeometry.RegionTypeMonsterMovement && state.Spawns.Any(row => row.Region == region.Id);
}

public sealed record AddNpcCommand(int CellX, int CellY, int Type, string Name, string SpriteFile, string TalkTable) : IEditCommand
{
    public EditRefusal? Check(EditContext context) => context.CheckNpcCell(CellX, CellY);

    public EditState Apply(EditState state)
    {
        var next = state.WithNewKey(out var key);
        var npc = new EditNpc(key, EditIds.NextPointId(state), ZoneGeometry.CentreOf(CellX), ZoneGeometry.CentreOf(CellY), Type, 0, 0, Name, SpriteFile, TalkTable, string.Empty);
        return next with { Npcs = next.Npcs.Add(npc) };
    }
}

public sealed record AddArtObjectCommand(int CellX, int CellY, string Name, int Layer, string LayerName) : IEditCommand
{
    public EditRefusal? Check(EditContext context) => context.Geometry.ContainsCell(CellX, CellY) ? null : new EditRefusal(MapStr.RefuseOutside);

    public EditState Apply(EditState state)
    {
        var next = state.WithNewKey(out var key);
        return next with { Art = next.Art.Add(new EditArtObject(key, Layer, LayerName, Name, ZoneGeometry.CentreOf(CellX), ZoneGeometry.CentreOf(CellY))) };
    }
}

public sealed record AddPointCommand(int CellX, int CellY, int Type) : IEditCommand
{
    public EditRefusal? Check(EditContext context) => context.CheckCell(CellX, CellY);

    public EditState Apply(EditState state)
    {
        var next = state.WithNewKey(out var key);
        var id = Type == MapPointTypes.Npc ? EditIds.NextPointId(state) : 1 + state.Points.Where(point => point.Type == Type).Select(point => point.Id).DefaultIfEmpty(-1).Max();
        return next with { Points = next.Points.Add(new EditPoint(key, id, Type, 0, ZoneGeometry.CentreOf(CellX), ZoneGeometry.CentreOf(CellY))) };
    }
}

public sealed record AddRegionCommand(int CellX, int CellY, int Type, int Cells) : IEditCommand
{
    public EditRefusal? Check(EditContext context) => context.CheckCell(CellX, CellY);

    public EditState Apply(EditState state)
    {
        var next = state.WithNewKey(out var key);
        var half = Cells / 2;
        var x1 = (CellX - half) * ZoneGeometry.CellSize;
        var y1 = (CellY - half) * ZoneGeometry.CellSize;
        return next with { Regions = next.Regions.Add(new EditRegion(key, EditIds.NextRegionId(state, Type), Type, 0, x1, y1, x1 + Cells * ZoneGeometry.CellSize, y1 + Cells * ZoneGeometry.CellSize)) };
    }
}

public sealed record AddSpawnCommand(int CellX, int CellY, int MonsterId, string Name, string SpriteFile, string Table, int Cells) : IEditCommand
{
    public EditRefusal? Check(EditContext context) => context.CheckCell(CellX, CellY);

    public EditState Apply(EditState state)
    {
        var regionId = EditIds.NextRegionId(state, ZoneGeometry.RegionTypeMonsterMovement);
        var next = state.WithNewKey(out var regionKey).WithNewKey(out var pointKey).WithNewKey(out var rowKey);
        var half = Cells / 2;
        var x1 = (CellX - half) * ZoneGeometry.CellSize;
        var y1 = (CellY - half) * ZoneGeometry.CellSize;
        var region = new EditRegion(regionKey, regionId, ZoneGeometry.RegionTypeMonsterMovement, 0, x1, y1, x1 + Cells * ZoneGeometry.CellSize, y1 + Cells * ZoneGeometry.CellSize);
        var point = new EditPoint(pointKey, regionId, ZoneGeometry.PointTypeRegionSpawn, 0, ZoneGeometry.CentreOf(CellX), ZoneGeometry.CentreOf(CellY));
        var row = new EditSpawnRow(rowKey, MonsterId, Name, SpriteFile, 1.0, 3, 6, string.Empty, regionId, Table);
        return next with { Regions = next.Regions.Add(region), Points = next.Points.Add(point), Spawns = next.Spawns.Add(row) };
    }
}

public sealed record MoveItemCommand(string Key, MapObjectKind Kind, int DeltaX, int DeltaY) : IEditCommand
{
    public EditRefusal? Check(EditContext context)
    {
        switch (Kind)
        {
            case MapObjectKind.Npc:
            {
                var npc = context.State.Npcs.FirstOrDefault(item => item.Key == Key);
                if (npc is null) return new EditRefusal(MapStr.RefuseMissing);
                return context.CheckNpcCell(ZoneGeometry.CellOf(npc.X + DeltaX), ZoneGeometry.CellOf(npc.Y + DeltaY), Key);
            }

            case MapObjectKind.Art:
            {
                var art = context.State.Art.FirstOrDefault(item => item.Key == Key);
                if (art is null) return new EditRefusal(MapStr.RefuseMissing);
                return context.Geometry.ContainsCell(ZoneGeometry.CellOf(art.X + DeltaX), ZoneGeometry.CellOf(art.Y + DeltaY)) ? null : new EditRefusal(MapStr.RefuseOutside);
            }

            case MapObjectKind.Point:
            {
                var point = context.State.Points.FirstOrDefault(item => item.Key == Key);
                if (point is null) return new EditRefusal(MapStr.RefuseMissing);
                return context.CheckCell(ZoneGeometry.CellOf(point.X + DeltaX), ZoneGeometry.CellOf(point.Y + DeltaY));
            }

            default:
            {
                var region = context.State.Regions.FirstOrDefault(item => item.Key == Key);
                if (region is null) return new EditRefusal(MapStr.RefuseMissing);
                if (EditContext.IsOriginal(Key)) return new EditRefusal(MapStr.RefuseOriginalArea);
                var cell = context.CheckCell(ZoneGeometry.CellOf(region.X1 + DeltaX), ZoneGeometry.CellOf(region.Y1 + DeltaY));
                return cell is not null && (context.Geometry.ContainsCell(ZoneGeometry.CellOf(region.X1 + DeltaX), ZoneGeometry.CellOf(region.Y1 + DeltaY)) is false) ? cell : null;
            }
        }
    }

    public EditState Apply(EditState state)
    {
        switch (Kind)
        {
            case MapObjectKind.Npc:
                return state with { Npcs = Replace(state.Npcs, Key, npc => npc with { X = npc.X + DeltaX, Y = npc.Y + DeltaY }) };
            case MapObjectKind.Art:
                return state with { Art = Replace(state.Art, Key, art => art with { X = art.X + DeltaX, Y = art.Y + DeltaY }) };
            case MapObjectKind.Point:
                return state with { Points = Replace(state.Points, Key, point => point with { X = point.X + DeltaX, Y = point.Y + DeltaY }) };
            default:
            {
                var region = state.Regions.First(item => item.Key == Key);
                var spawn = EditIds.IsSpawnRegion(state, region);
                var points = spawn
                    ? state.Points.Select(point => point.Type == ZoneGeometry.PointTypeRegionSpawn && point.Id == region.Id && EditState.IsAdded(point.Key) ? point with { X = point.X + DeltaX, Y = point.Y + DeltaY } : point).ToImmutableList()
                    : state.Points;
                return state with { Regions = Replace(state.Regions, Key, item => item with { X1 = item.X1 + DeltaX, Y1 = item.Y1 + DeltaY, X2 = item.X2 + DeltaX, Y2 = item.Y2 + DeltaY }), Points = points };
            }
        }
    }

    internal static ImmutableList<T> Replace<T>(ImmutableList<T> list, string key, Func<T, T> change)
        where T : class
    {
        for (var i = 0; i < list.Count; i++)
        {
            var item = list[i];
            if (string.Equals(KeyOf(item), key, StringComparison.Ordinal)) return list.SetItem(i, change(item));
        }

        return list;
    }

    internal static string KeyOf<T>(T item) => item switch
    {
        EditNpc npc => npc.Key,
        EditPoint point => point.Key,
        EditRegion region => region.Key,
        EditSpawnRow row => row.Key,
        EditArtObject art => art.Key,
        _ => string.Empty,
    };
}

public sealed record DeleteItemCommand(string Key, MapObjectKind Kind) : IEditCommand
{
    public EditRefusal? Check(EditContext context)
    {
        if (Kind is MapObjectKind.Region or MapObjectKind.Spawn && EditContext.IsOriginal(Key)) return new EditRefusal(MapStr.RefuseOriginalArea);
        return null;
    }

    public EditState Apply(EditState state)
    {
        switch (Kind)
        {
            case MapObjectKind.Npc:
                return state with { Npcs = state.Npcs.RemoveAll(npc => npc.Key == Key) };
            case MapObjectKind.Art:
                return state with { Art = state.Art.RemoveAll(art => art.Key == Key) };
            case MapObjectKind.Point:
                return state with { Points = state.Points.RemoveAll(point => point.Key == Key) };
            default:
            {
                var region = state.Regions.FirstOrDefault(item => item.Key == Key);
                if (region is null) return state;
                var spawn = EditIds.IsSpawnRegion(state, region);
                return state with
                {
                    Regions = state.Regions.RemoveAll(item => item.Key == Key),
                    Points = spawn ? state.Points.RemoveAll(point => point.Type == ZoneGeometry.PointTypeRegionSpawn && point.Id == region.Id && EditState.IsAdded(point.Key)) : state.Points,
                    Spawns = spawn ? state.Spawns.RemoveAll(row => row.Region == region.Id && EditState.IsAdded(row.Key)) : state.Spawns,
                };
            }
        }
    }
}

public sealed record SetNpcCommand(string Key, int? Type = null, int? Facing = null, bool? ThirdEye = null, int? CellX = null, int? CellY = null) : IEditCommand
{
    public EditRefusal? Check(EditContext context)
    {
        var npc = context.State.Npcs.FirstOrDefault(item => item.Key == Key);
        if (npc is null) return new EditRefusal(MapStr.RefuseMissing);
        if (Type is { } type && (type < 1 || context.Character(type) is null)) return new EditRefusal(MapStr.RefuseUnknownType, type);
        if (Facing is { } facing && facing is < 0 or > 7) return new EditRefusal(MapStr.RefuseBadNumber);
        if (ThirdEye is { } eye)
        {
            if (eye && !npc.ThirdEyeOnly && Resolve(context, npc) is null) return new EditRefusal(MapStr.RefuseNoFreeType);
            if (!eye && npc.ThirdEyeOnly && npc.BaseType == 0) return new EditRefusal(MapStr.RefuseThirdEyeBase);
        }

        if (CellX is not null || CellY is not null) return context.CheckNpcCell(CellX ?? ZoneGeometry.CellOf(npc.X), CellY ?? ZoneGeometry.CellOf(npc.Y), Key);
        return null;
    }

    public EditState Apply(EditState state) => state with
    {
        Npcs = MoveItemCommand.Replace(state.Npcs, Key, npc =>
        {
            var changed = npc;
            if (Type is { } type) changed = changed with { Type = type, BaseType = 0 };
            if (Facing is { } facing) changed = changed with { Facing = facing };
            if (CellX is { } cx) changed = changed with { X = ZoneGeometry.CentreOf(cx) };
            if (CellY is { } cy) changed = changed with { Y = ZoneGeometry.CentreOf(cy) };
            return changed;
        }),
    };

    public EditState ApplyIn(EditContext context)
    {
        var state = Apply(context.State);
        if (ThirdEye is not { } eye) return state;
        var npc = state.Npcs.First(item => item.Key == Key);
        if (eye && !npc.ThirdEyeOnly)
        {
            var shadow = Resolve(context, npc)!.Value;
            return state with { Npcs = MoveItemCommand.Replace(state.Npcs, Key, item => item with { Type = shadow, BaseType = npc.Type }) };
        }

        if (!eye && npc.ThirdEyeOnly)
        {
            var restored = npc.BaseType;
            return state with { Npcs = MoveItemCommand.Replace(state.Npcs, Key, item => item with { Type = restored, BaseType = 0 }) };
        }

        return state;
    }

    private static int? Resolve(EditContext context, EditNpc npc)
    {
        var shared = context.State.Npcs.FirstOrDefault(item => item.BaseType == npc.Type && item.ThirdEyeOnly);
        if (shared is not null) return shared.Type;
        var used = context.State.Npcs.Select(item => item.Type).ToHashSet();
        foreach (var free in context.FreeShadowTypes)
        {
            if (!used.Contains(free)) return free;
        }

        return null;
    }
}

public sealed record SetPointCommand(string Key, int? Type = null, int? Param = null, int? CellX = null, int? CellY = null) : IEditCommand
{
    public EditRefusal? Check(EditContext context)
    {
        var point = context.State.Points.FirstOrDefault(item => item.Key == Key);
        if (point is null) return new EditRefusal(MapStr.RefuseMissing);
        if (Type is < 0 || Param is < 0) return new EditRefusal(MapStr.RefuseBadNumber);
        if (CellX is not null || CellY is not null) return context.CheckCell(CellX ?? ZoneGeometry.CellOf(point.X), CellY ?? ZoneGeometry.CellOf(point.Y));
        return null;
    }

    public EditState Apply(EditState state) => state with
    {
        Points = MoveItemCommand.Replace(state.Points, Key, point =>
        {
            var changed = point;
            if (Type is { } type) changed = changed with { Type = type };
            if (Param is { } param) changed = changed with { Param = param };
            if (CellX is { } cx) changed = changed with { X = ZoneGeometry.CentreOf(cx) };
            if (CellY is { } cy) changed = changed with { Y = ZoneGeometry.CentreOf(cy) };
            return changed;
        }),
    };
}

public sealed record SetRegionCommand(string Key, int? Destination = null, int? Param = null, int? X1 = null, int? Y1 = null, int? X2 = null, int? Y2 = null) : IEditCommand
{
    public EditRefusal? Check(EditContext context)
    {
        var region = context.State.Regions.FirstOrDefault(item => item.Key == Key);
        if (region is null) return new EditRefusal(MapStr.RefuseMissing);
        if (EditContext.IsOriginal(Key)) return new EditRefusal(MapStr.RefuseOriginalArea);
        if (Destination is { } destination && !context.MapIds.Contains(destination)) return new EditRefusal(MapStr.RefuseUnknownMap, destination);
        var x1 = X1 ?? region.X1;
        var y1 = Y1 ?? region.Y1;
        var x2 = X2 ?? region.X2;
        var y2 = Y2 ?? region.Y2;
        if (x2 - x1 < ZoneGeometry.CellSize || y2 - y1 < ZoneGeometry.CellSize) return new EditRefusal(MapStr.RefuseTooSmall);
        return null;
    }

    public EditState Apply(EditState state) => state with
    {
        Regions = MoveItemCommand.Replace(state.Regions, Key, region => region with
        {
            Param = Destination ?? Param ?? region.Param,
            X1 = X1 ?? region.X1,
            Y1 = Y1 ?? region.Y1,
            X2 = X2 ?? region.X2,
            Y2 = Y2 ?? region.Y2,
        }),
    };
}

public sealed record SetSpawnCommand(string RegionKey, int? MonsterId = null, int? Average = null, int? Maximum = null, double? Ratio = null, string? TimeTable = null) : IEditCommand
{
    public EditRefusal? Check(EditContext context)
    {
        var region = context.State.Regions.FirstOrDefault(item => item.Key == RegionKey);
        if (region is null) return new EditRefusal(MapStr.RefuseMissing);
        if (EditContext.IsOriginal(RegionKey)) return new EditRefusal(MapStr.RefuseOriginalArea);
        if (MonsterId is { } monster)
        {
            if (context.Character(monster) is null) return new EditRefusal(MapStr.RefuseUnknownType, monster);
        }

        if (Average is < 0 || Maximum is < 0 || Ratio is < 0) return new EditRefusal(MapStr.RefuseBadNumber);
        return null;
    }

    public EditState Apply(EditState state)
    {
        var region = state.Regions.First(item => item.Key == RegionKey);
        return state with
        {
            Spawns = state.Spawns.Select(row => row.Region != region.Id || !EditState.IsAdded(row.Key) ? row : row with
            {
                MonsterId = MonsterId ?? row.MonsterId,
                Average = Average ?? row.Average,
                Maximum = Maximum ?? row.Maximum,
                Ratio = Ratio ?? row.Ratio,
                TimeTable = TimeTable ?? row.TimeTable,
            }).ToImmutableList(),
        };
    }

    public EditState ApplyIn(EditContext context)
    {
        var state = Apply(context.State);
        if (MonsterId is not { } monster || context.Character(monster) is not { } character) return state;
        var region = state.Regions.First(item => item.Key == RegionKey);
        return state with { Spawns = state.Spawns.Select(row => row.Region == region.Id && EditState.IsAdded(row.Key) ? row with { Name = character.Name, SpriteFile = character.SpriteFile } : row).ToImmutableList() };
    }
}

public sealed record PaintCellsCommand(IReadOnlyList<(int CellX, int CellY)> Cells, byte Value) : IEditCommand
{
    public EditRefusal? Check(EditContext context) => Cells.Any(cell => context.Geometry.ContainsCell(cell.CellX, cell.CellY)) ? null : new EditRefusal(MapStr.RefuseOutside);

    public EditState Apply(EditState state) => state;

    public EditState ApplyIn(EditContext context)
    {
        var geometry = context.Geometry;
        var cells = context.State.Cells.ToBuilder();
        foreach (var (cx, cy) in Cells)
        {
            if (!geometry.ContainsCell(cx, cy)) continue;
            var index = cy * geometry.CellsX + cx;
            cells[index] = Value;
        }

        return context.State with { Cells = cells.ToImmutable() };
    }
}

public sealed record PaintTilesCommand(int Layer, IReadOnlyList<(int TileX, int TileY)> Cells, uint Value) : IEditCommand
{
    public EditRefusal? Check(EditContext context)
    {
        if (context.Tiles is not { } grid || grid.Find(Layer) is not { } layer) return new EditRefusal(MapStr.RefuseNoTiles);
        if (!grid.IsValid(Value)) return new EditRefusal(MapStr.RefuseBadTile);
        return Cells.Any(cell => cell.TileX >= 0 && cell.TileY >= 0 && cell.TileX < layer.TilesX && cell.TileY < layer.TilesY) ? null : new EditRefusal(MapStr.RefuseOutside);
    }

    public EditState Apply(EditState state) => state;

    public EditState ApplyIn(EditContext context)
    {
        var grid = context.Tiles!;
        var layer = grid.Find(Layer)!;
        var cells = context.State.TileCells.ToBuilder();
        foreach (var (x, y) in Cells)
        {
            if (x < 0 || y < 0 || x >= layer.TilesX || y >= layer.TilesY) continue;
            var index = y * layer.TilesX + x;
            if (grid.Original(Layer, index) == Value) cells.Remove((Layer, index));
            else cells[(Layer, index)] = Value;
        }

        return context.State with { TileCells = cells.ToImmutable() };
    }
}
