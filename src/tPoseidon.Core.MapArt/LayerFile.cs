using System.Buffers.Binary;
using System.Text;

namespace tPoseidon.Core.MapArt;

public enum LayerKind
{
    Npc = 0,
    Tile = 2,
    Ground = 3,
    Water = 4,
    Shadow = 5,
    Main = 6,
}

public sealed record LayerObjectAdd(int Layer, int X, int Y, string Name);

public sealed record MapObject(int X, int Y, string Name, int Reserved0, int Reserved12, int PortalFlag, int PortalDestination);

public sealed class MapLayer
{
    public required string Name { get; init; }
    public required int Kind { get; init; }
    public required int TilesX { get; init; }
    public required int TilesY { get; init; }
    public required uint[] Cells { get; init; }
    public required IReadOnlyList<MapObject> Objects { get; init; }
    public ushort[] Bitmap { get; init; } = Array.Empty<ushort>();
    public int BitmapWidth { get; init; }
    public int BitmapHeight { get; init; }
    public bool HasBitmap => BitmapWidth > 0 && Bitmap.Length == BitmapWidth * BitmapHeight;
    public bool HasTiles => TilesX > 0 && TilesY > 0 && Cells.Length == TilesX * TilesY;
}

public static class LayerFile
{
    public const int LayerHeaderBytes = 68;
    public const int NameBytes = 32;
    public const int KindOffset = 36;
    public const int BodySizeOffset = 56;
    public const int TilesXOffset = 60;
    public const int TilesYOffset = 64;
    public const int ObjectBytes = 56;
    public const int ObjectNameOffset = 16;
    public const int ObjectPortalOffset = 48;
    public const int MaxLayers = 64;

    public static IReadOnlyList<MapLayer> Read(byte[] lyrFile)
    {
        ArgumentNullException.ThrowIfNull(lyrFile);
        var data = PackedFile.Unpack(lyrFile, PackedFile.LayerMagic);
        var korean = CodePagesEncodingProvider.Instance.GetEncoding(949)!;
        var layers = new List<MapLayer>();
        foreach (var entry in Entries(data))
        {
            layers.Add(ReadLayer(data, entry.At, entry.BodySize, entry.CountAt + 4, entry.Count, korean));
        }

        return layers;
    }

    public readonly record struct LayerEntry(int At, int BodySize, int CountAt, int Count);

    public static IReadOnlyList<LayerEntry> Entries(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        for (var entries = 1; entries <= MaxLayers && entries * 4 <= data.Length; entries++)
        {
            var offsets = new uint[entries];
            for (var i = 0; i < entries; i++) offsets[i] = U32(data, i * 4);
            var ascending = true;
            for (var i = 1; i < entries && ascending; i++) ascending = offsets[i - 1] < offsets[i];
            if (!ascending) continue;
            var tableEnd = entries * 4;
            var found = new List<LayerEntry>(entries);
            var consistent = true;
            for (var i = 0; i < entries && consistent; i++)
            {
                var at = (long)tableEnd + offsets[i];
                if (at + LayerHeaderBytes + 4 > data.Length) { consistent = false; break; }
                var bodySize = U32(data, (int)at + BodySizeOffset);
                var countAt = at + LayerHeaderBytes + bodySize;
                if (countAt + 4 > data.Length) { consistent = false; break; }
                var count = (int)U32(data, (int)countAt);
                var end = countAt + 4 + (long)count * ObjectBytes;
                var next = i + 1 < entries ? tableEnd + offsets[i + 1] : data.Length;
                if (end != next) { consistent = false; break; }
                found.Add(new LayerEntry((int)at, (int)bodySize, (int)countAt, count));
            }

            if (consistent) return found;
        }

        throw new InvalidDataException("The layer file layout is not recognised.");
    }

    public static byte[] Pack(byte[] unpacked)
    {
        ArgumentNullException.ThrowIfNull(unpacked);
        using var compressed = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Fastest, true))
        {
            zlib.Write(unpacked, 0, unpacked.Length);
        }

        var body = compressed.ToArray();
        var file = new byte[PackedFile.HeaderBytes + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(file, PackedFile.LayerMagic);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), (uint)unpacked.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), (uint)body.Length);
        body.CopyTo(file, PackedFile.HeaderBytes);
        return file;
    }

    public static byte[] Patch(byte[] packed, IReadOnlyList<LayerObjectAdd> additions)
    {
        ArgumentNullException.ThrowIfNull(packed);
        ArgumentNullException.ThrowIfNull(additions);
        if (additions.Count == 0) return packed;
        return Pack(AddObjects(PackedFile.Unpack(packed, PackedFile.LayerMagic), additions));
    }

    public static byte[] AddObjects(byte[] unpacked, IReadOnlyList<LayerObjectAdd> additions)
    {
        ArgumentNullException.ThrowIfNull(unpacked);
        ArgumentNullException.ThrowIfNull(additions);
        var entries = Entries(unpacked);
        var korean = CodePagesEncodingProvider.Instance.GetEncoding(949)!;
        var count = entries.Count;
        var output = new MemoryStream();
        var shifts = new int[count];
        var extra = 0;
        for (var i = 0; i < count; i++)
        {
            shifts[i] = extra;
            extra += additions.Count(add => add.Layer == i) * ObjectBytes;
        }

        var buffer = new byte[4];
        for (var i = 0; i < count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, (uint)(U32(unpacked, i * 4) + shifts[i]));
            output.Write(buffer);
        }

        for (var i = 0; i < count; i++)
        {
            var entry = entries[i];
            var layerAdds = additions.Where(add => add.Layer == i).ToList();
            var objectsEnd = entry.CountAt + 4 + entry.Count * ObjectBytes;
            output.Write(unpacked, entry.At, entry.CountAt - entry.At);
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, (uint)(entry.Count + layerAdds.Count));
            output.Write(buffer);
            output.Write(unpacked, entry.CountAt + 4, entry.Count * ObjectBytes);
            foreach (var add in layerAdds)
            {
                var record = new byte[ObjectBytes];
                BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(4), add.X);
                BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(8), add.Y);
                var name = korean.GetBytes(add.Name);
                if (name.Length >= NameBytes) throw new ArgumentException("The sprite name is too long.", nameof(additions));
                name.CopyTo(record, ObjectNameOffset);
                output.Write(record);
            }

            if (objectsEnd != (i + 1 < count ? entries[i + 1].At : unpacked.Length)) throw new InvalidDataException("The layer file layout is not recognised.");
        }

        return output.ToArray();
    }

    private static MapLayer ReadLayer(byte[] data, int at, int bodySize, int objectsAt, int count, Encoding korean)
    {
        var tilesX = (int)U32(data, at + TilesXOffset);
        var tilesY = (int)U32(data, at + TilesYOffset);
        var cells = Array.Empty<uint>();
        if (bodySize == tilesX * tilesY * 4 && bodySize > 0)
        {
            cells = new uint[tilesX * tilesY];
            Buffer.BlockCopy(data, at + LayerHeaderBytes, cells, 0, bodySize);
        }
        var bitmap = Array.Empty<ushort>();
        var bitmapWidth = 0;
        var bitmapHeight = 0;
        if (cells.Length == 0 && tilesX > 0 && tilesY > 0 && bodySize == tilesX * tilesY * 2)
        {
            bitmap = new ushort[tilesX * tilesY];
            Buffer.BlockCopy(data, at + LayerHeaderBytes, bitmap, 0, bodySize);
            bitmapWidth = tilesX;
            bitmapHeight = tilesY;
        }
        var objects = new MapObject[count];
        for (var i = 0; i < count; i++)
        {
            var o = objectsAt + i * ObjectBytes;
            objects[i] = new MapObject(
                BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(o + 4)),
                BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(o + 8)),
                Name(data, o + ObjectNameOffset, korean),
                (int)U32(data, o),
                (int)U32(data, o + 12),
                (int)U32(data, o + ObjectPortalOffset),
                (int)U32(data, o + ObjectPortalOffset + 4));
        }
        return new MapLayer
        {
            Name = Name(data, at, korean),
            Kind = (int)U32(data, at + KindOffset),
            TilesX = cells.Length > 0 ? tilesX : 0,
            TilesY = cells.Length > 0 ? tilesY : 0,
            Cells = cells,
            Objects = objects,
            Bitmap = bitmap,
            BitmapWidth = bitmapWidth,
            BitmapHeight = bitmapHeight,
        };
    }

    private static string Name(byte[] data, int at, Encoding korean)
    {
        var end = Array.IndexOf(data, (byte)0, at, NameBytes);
        return korean.GetString(data, at, (end < 0 ? NameBytes : end - at));
    }

    private static uint U32(byte[] data, int at) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at, 4));
}
