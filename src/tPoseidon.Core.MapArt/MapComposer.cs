using tPoseidon.Core.Common;
using tPoseidon.Core.ClientArt;

namespace tPoseidon.Core.MapArt;

public sealed class MapArtSource
{
    public required IReadOnlyList<MapLayer> Layers { get; init; }
    public required IReadOnlyList<TileSet> TileSets { get; init; }
    public required SpriteBank Sprites { get; init; }

    public int Width => Layers.Where(l => l.HasTiles).Select(l => l.TilesX * TileSet.TileSide).Concat(Layers.Where(l => l.HasBitmap).Select(l => l.BitmapWidth)).FirstOrDefault();

    public int Height => Layers.Where(l => l.HasTiles).Select(l => l.TilesY * TileSet.TileSide).Concat(Layers.Where(l => l.HasBitmap).Select(l => l.BitmapHeight)).FirstOrDefault();

    public static MapArtSource Load(string mapFolder, string mapName)
    {
        ArgumentException.ThrowIfNullOrEmpty(mapFolder);
        ArgumentException.ThrowIfNullOrEmpty(mapName);
        var lyr = Read(Path.Combine(mapFolder, mapName + ".lyr"));
        var til = Read(Path.Combine(mapFolder, mapName + ".til"));
        var bac = Read(Path.Combine(mapFolder, mapName + ".bac"));
        return new MapArtSource
        {
            Layers = LayerFile.Read(lyr),
            TileSets = TileSetFile.Read(til),
            Sprites = SpriteBank.Parse(bac, true),
        };
    }

    private static byte[] Read(string path) => File.ReadAllBytes(PatchedClient.Locate(path) ?? path);

    public static MapArtSource? TryLoad(string mapFolder, string mapName)
    {
        ArgumentException.ThrowIfNullOrEmpty(mapFolder);
        ArgumentException.ThrowIfNullOrEmpty(mapName);
        foreach (var extension in new[] { ".lyr", ".til", ".bac" })
        {
            if (!File.Exists(Path.Combine(mapFolder, mapName + extension))) return null;
        }

        try
        {
            var source = Load(mapFolder, mapName);
            return source.Width > 0 && source.Height > 0 ? source : null;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or ArgumentException or OverflowException or IndexOutOfRangeException)
        {
            return null;
        }
    }
}

internal readonly record struct IndexedObject(int Sequence, int Layer, MapObject Object, SpriteAnimation Animation, SpriteBounds Bounds);

public sealed record TileLayerInfo(int Index, string Name, int Kind, int TilesX, int TilesY);

public sealed class MapRenderer
{
    public const int IndexCell = 512;

    private readonly MapArtSource _source;
    private readonly Dictionary<(int X, int Y), List<IndexedObject>> _grid = [];
    private volatile IReadOnlyDictionary<(int Layer, int Index), uint>? _tileOverlay;

    public MapRenderer(MapArtSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        Width = source.Width;
        Height = source.Height;
        var sequence = 0;
        for (var layerIndex = 0; layerIndex < source.Layers.Count; layerIndex++)
        {
            foreach (var obj in source.Layers[layerIndex].Objects)
            {
                var animation = source.Sprites.Find(obj.Name);
                if (animation is null || source.Sprites.Bounds(animation) is not { } bounds)
                {
                    MissingObjects++;
                    continue;
                }

                var indexed = new IndexedObject(sequence++, layerIndex, obj, animation, bounds);
                var left = obj.X + bounds.Left;
                var top = obj.Y + bounds.Top;
                for (var cy = Math.Max(0, FloorDivide(top)); cy <= FloorDivide(obj.Y + bounds.Bottom - 1) && cy * IndexCell < Height; cy++)
                {
                    for (var cx = Math.Max(0, FloorDivide(left)); cx <= FloorDivide(obj.X + bounds.Right - 1) && cx * IndexCell < Width; cx++)
                    {
                        if (!_grid.TryGetValue((cx, cy), out var list)) _grid[(cx, cy)] = list = [];
                        list.Add(indexed);
                    }
                }
            }
        }
    }

    public int Width { get; }

    public int Height { get; }

    public int MissingObjects { get; }

    public MapArtSource Source => _source;

    public IReadOnlyList<TileLayerInfo> TileLayers
    {
        get
        {
            var found = new List<TileLayerInfo>();
            for (var index = 0; index < _source.Layers.Count; index++)
            {
                var layer = _source.Layers[index];
                if (layer.HasTiles) found.Add(new TileLayerInfo(index, layer.Name, layer.Kind, layer.TilesX, layer.TilesY));
            }

            return found;
        }
    }

    public uint OriginalCell(int layer, int index) => _source.Layers[layer].Cells[index];

    public uint CellAt(int layer, int index) =>
        _tileOverlay is { } overlay && overlay.TryGetValue((layer, index), out var value) ? value : _source.Layers[layer].Cells[index];

    public void SetTileOverlay(IReadOnlyDictionary<(int Layer, int Index), uint>? overlay) => _tileOverlay = overlay is { Count: > 0 } ? overlay : null;

    public void RenderTileCell(uint cell, byte[] rgba)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        if (rgba.Length < TileSet.TileUnits * 4) throw new ArgumentException("The pixel buffer is too small.", nameof(rgba));
        Array.Clear(rgba, 0, TileSet.TileUnits * 4);
        var set = (int)((cell >> 16) & 0xFF);
        var index = (int)(cell & 0xFFFF);
        if (set >= _source.TileSets.Count || index >= _source.TileSets[set].TileCount) return;
        var flipX = ((cell >> 24) & 1) != 0;
        var flipY = ((cell >> 24) & 2) != 0;
        var tile = _source.TileSets[set].Tile(index);
        var side = TileSet.TileSide;
        for (var row = 0; row < side; row++)
        {
            var sourceRow = (flipY ? side - 1 - row : row) * side;
            for (var column = 0; column < side; column++)
            {
                var value = tile[sourceRow + (flipX ? side - 1 - column : column)];
                if (value == TileSet.Transparent555) continue;
                PutOpaque(rgba, (row * side + column) * 4, value);
            }
        }
    }

    public void Render(Func<int, bool> layerVisible, int x, int y, int width, int height, byte[] rgba)
    {
        ArgumentNullException.ThrowIfNull(layerVisible);
        ArgumentNullException.ThrowIfNull(rgba);
        if (rgba.Length < width * height * 4) throw new ArgumentException("The pixel buffer is too small.", nameof(rgba));
        Array.Clear(rgba, 0, width * height * 4);
        var objects = ObjectsIn(x, y, width, height);
        var next = 0;
        for (var layerIndex = 0; layerIndex < _source.Layers.Count; layerIndex++)
        {
            var layer = _source.Layers[layerIndex];
            var visible = layerVisible(layerIndex);
            if (visible)
            {
                if (layer.HasBitmap) DrawBitmap(rgba, x, y, width, height, layer);
                if (layer.HasTiles) DrawTiles(rgba, x, y, width, height, layer, layerIndex);
            }

            while (next < objects.Count && objects[next].Layer == layerIndex)
            {
                if (visible) DrawObject(rgba, x, y, width, height, objects[next]);
                next++;
            }
        }
    }

    public void RenderTile(Func<int, bool> layerVisible, int level, int tileX, int tileY, byte[] rgba)
    {
        ArgumentNullException.ThrowIfNull(layerVisible);
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        var side = IndexCell << level;
        if (level == 0)
        {
            Render(layerVisible, tileX * side, tileY * side, IndexCell, IndexCell, rgba);
            return;
        }

        Array.Clear(rgba, 0, IndexCell * IndexCell * 4);
        var scratch = new byte[IndexCell * IndexCell * 4];
        var factor = 1 << level;
        var span = IndexCell / factor;
        for (var sy = 0; sy < factor; sy++)
        {
            for (var sx = 0; sx < factor; sx++)
            {
                var worldX = tileX * side + sx * IndexCell;
                var worldY = tileY * side + sy * IndexCell;
                if (worldX >= Width || worldY >= Height) continue;
                Render(layerVisible, worldX, worldY, IndexCell, IndexCell, scratch);
                Downsample(scratch, factor, rgba, sx * span, sy * span, span);
            }
        }
    }

    public static int LevelForZoom(double zoom, int maxLevel = 3)
    {
        var level = 0;
        while (level < maxLevel && zoom < 1.0 / (1 << (level + 1)) * 1.05) level++;
        return level;
    }

    private static int FloorDivide(int value) => value >= 0 ? value / IndexCell : -((-value + IndexCell - 1) / IndexCell);

    private List<IndexedObject> ObjectsIn(int x, int y, int width, int height)
    {
        var found = new List<IndexedObject>();
        var seen = new HashSet<int>();
        for (var cy = Math.Max(0, FloorDivide(y)); cy <= FloorDivide(y + height - 1); cy++)
        {
            for (var cx = Math.Max(0, FloorDivide(x)); cx <= FloorDivide(x + width - 1); cx++)
            {
                if (!_grid.TryGetValue((cx, cy), out var list)) continue;
                foreach (var item in list)
                {
                    if (seen.Add(item.Sequence)) found.Add(item);
                }
            }
        }

        found.Sort(static (a, b) => a.Sequence.CompareTo(b.Sequence));
        return found;
    }

    private static void Downsample(byte[] source, int factor, byte[] target, int targetX, int targetY, int span)
    {
        var area = factor * factor;
        for (var ty = 0; ty < span; ty++)
        {
            for (var tx = 0; tx < span; tx++)
            {
                var r = 0;
                var g = 0;
                var b = 0;
                var a = 0;
                for (var dy = 0; dy < factor; dy++)
                {
                    var row = ((ty * factor + dy) * IndexCell + tx * factor) * 4;
                    for (var dx = 0; dx < factor; dx++)
                    {
                        var o = row + dx * 4;
                        var alpha = source[o + 3];
                        r += source[o] * alpha;
                        g += source[o + 1] * alpha;
                        b += source[o + 2] * alpha;
                        a += alpha;
                    }
                }

                var d = ((targetY + ty) * IndexCell + targetX + tx) * 4;
                if (a == 0) continue;
                target[d] = (byte)(r / a);
                target[d + 1] = (byte)(g / a);
                target[d + 2] = (byte)(b / a);
                target[d + 3] = (byte)(a / area);
            }
        }
    }

    private static void DrawBitmap(byte[] canvas, int x, int y, int width, int height, MapLayer layer)
    {
        var right = Math.Min(x + width, layer.BitmapWidth);
        var bottom = Math.Min(y + height, layer.BitmapHeight);
        for (var py = Math.Max(y, 0); py < bottom; py++)
        {
            for (var px = Math.Max(x, 0); px < right; px++)
            {
                var value = layer.Bitmap[py * layer.BitmapWidth + px];
                if (value == TileSet.Transparent555) continue;
                PutOpaque(canvas, ((py - y) * width + (px - x)) * 4, value);
            }
        }
    }

    private void DrawTiles(byte[] canvas, int x, int y, int width, int height, MapLayer layer, int layerIndex)
    {
        var overlay = _tileOverlay;
        var side = TileSet.TileSide;
        var firstX = Math.Max(0, x / side);
        var firstY = Math.Max(0, y / side);
        var lastX = Math.Min(layer.TilesX - 1, (x + width - 1) / side);
        var lastY = Math.Min(layer.TilesY - 1, (y + height - 1) / side);
        for (var ty = firstY; ty <= lastY; ty++)
        {
            for (var tx = firstX; tx <= lastX; tx++)
            {
                var cellIndex = ty * layer.TilesX + tx;
                var cell = overlay is not null && overlay.TryGetValue((layerIndex, cellIndex), out var painted) ? painted : layer.Cells[cellIndex];
                var set = (int)((cell >> 16) & 0xFF);
                var index = (int)(cell & 0xFFFF);
                var flipX = ((cell >> 24) & 1) != 0;
                var flipY = ((cell >> 24) & 2) != 0;
                if (cell == 0 && layer.Kind == (int)LayerKind.Tile)
                {
                    set = 0;
                    index = 0;
                }
                else if (cell == 0)
                {
                    continue;
                }

                if (set >= _source.TileSets.Count || index >= _source.TileSets[set].TileCount) continue;
                var tile = _source.TileSets[set].Tile(index);
                for (var row = 0; row < side; row++)
                {
                    var py = ty * side + row - y;
                    if (py < 0 || py >= height) continue;
                    var sourceRow = (flipY ? side - 1 - row : row) * side;
                    for (var column = 0; column < side; column++)
                    {
                        var px = tx * side + column - x;
                        if (px < 0 || px >= width) continue;
                        var value = tile[sourceRow + (flipX ? side - 1 - column : column)];
                        if (value == TileSet.Transparent555) continue;
                        PutOpaque(canvas, (py * width + px) * 4, value);
                    }
                }
            }
        }
    }

    private void DrawObject(byte[] canvas, int x, int y, int width, int height, IndexedObject item)
    {
        foreach (var part in item.Animation.FirstFrame)
        {
            if (_source.Sprites.Image(part.Image) is not { } picture) continue;
            MapComposer.Blit(canvas, width, height, picture, item.Object.X + part.X - x, item.Object.Y + part.Y - y, (part.Flags & 1) != 0, (part.Flags & 2) != 0);
        }
    }

    private static void PutOpaque(byte[] canvas, int offset, ushort value)
    {
        var r = (value >> 10) & 31;
        var g = (value >> 5) & 31;
        var b = value & 31;
        canvas[offset] = (byte)((r << 3) | (r >> 2));
        canvas[offset + 1] = (byte)((g << 3) | (g >> 2));
        canvas[offset + 2] = (byte)((b << 3) | (b >> 2));
        canvas[offset + 3] = 255;
    }
}

public static class MapComposer
{
    public static void Blit(byte[] canvas, int width, int height, ClientPicture picture, int originX, int originY, bool flipX, bool flipY)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(picture);
        var x0 = Math.Max(originX, 0);
        var y0 = Math.Max(originY, 0);
        var x1 = Math.Min(originX + picture.Width, width);
        var y1 = Math.Min(originY + picture.Height, height);
        for (var y = y0; y < y1; y++)
        {
            var sy = flipY ? picture.Height - 1 - (y - originY) : y - originY;
            for (var x = x0; x < x1; x++)
            {
                var sx = flipX ? picture.Width - 1 - (x - originX) : x - originX;
                var s = (sy * picture.Width + sx) * 4;
                var a = picture.Rgba[s + 3];
                if (a == 0) continue;
                var d = (y * width + x) * 4;
                if (a == 255)
                {
                    canvas[d] = picture.Rgba[s];
                    canvas[d + 1] = picture.Rgba[s + 1];
                    canvas[d + 2] = picture.Rgba[s + 2];
                    canvas[d + 3] = 255;
                    continue;
                }

                canvas[d] = (byte)((picture.Rgba[s] * a + canvas[d] * (255 - a)) / 255);
                canvas[d + 1] = (byte)((picture.Rgba[s + 1] * a + canvas[d + 1] * (255 - a)) / 255);
                canvas[d + 2] = (byte)((picture.Rgba[s + 2] * a + canvas[d + 2] * (255 - a)) / 255);
                canvas[d + 3] = (byte)Math.Max(canvas[d + 3], a);
            }
        }
    }
}
