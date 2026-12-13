using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Content;

public sealed class MapPatchException(string key, params string[] args) : Exception(key)
{
    public string Key { get; } = key;

    public IReadOnlyList<string> Args { get; } = args;
}

public static class Md3Attributes
{
    private const int Signature = 0x5F4E444D;
    private const int HeaderSize = 96;
    private const int LayerCountOffset = 4 + 16 * 4;
    private const int LayerHeaderSize = 20;
    private const int AttributeLayerType = 1;
    private const int MaxLayers = 64;

    public static byte[] Apply(byte[] md3, AttributeDiffRecipe recipe, bool lenient = false)
    {
        ArgumentNullException.ThrowIfNull(md3);
        ArgumentNullException.ThrowIfNull(recipe);
        var (bodyAt, width, height) = Locate(md3);
        if (width != recipe.CellsX || height != recipe.CellsY) throw new MapPatchException(ContentMessages.RecipeGridDiffers, recipe.Base, width + "x" + height, recipe.CellsX + "x" + recipe.CellsY);
        var output = (byte[])md3.Clone();
        foreach (var run in recipe.Runs)
        {
            for (var i = 0; i < run.Count; i++)
            {
                var index = bodyAt + run.Y * width + run.X + i;
                if (output[index] != run.From && lenient) continue;
                if (output[index] != run.From) throw new MapPatchException(ContentMessages.RecipeCellDiffers, recipe.Base, (run.X + i).ToString(System.Globalization.CultureInfo.InvariantCulture), run.Y.ToString(System.Globalization.CultureInfo.InvariantCulture));
                output[index] = run.To;
            }
        }

        return output;
    }

    private static (int BodyAt, int Width, int Height) Locate(byte[] data)
    {
        if (data.Length < HeaderSize || BinaryPrimitives.ReadInt32LittleEndian(data) != Signature) throw new MapPatchException(ContentMessages.RecipeNotMd3);
        var layerCount = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(LayerCountOffset));
        if (layerCount is < 0 or > MaxLayers) throw new MapPatchException(ContentMessages.RecipeNotMd3);
        var offset = HeaderSize;
        for (var layer = 0; layer < layerCount; layer++)
        {
            if (offset + LayerHeaderSize > data.Length) throw new MapPatchException(ContentMessages.RecipeNotMd3);
            var type = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));
            var width = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset + 4));
            var height = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset + 8));
            var cellWidth = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset + 12));
            var cellHeight = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset + 16));
            offset += LayerHeaderSize;
            if (width <= 0 || height <= 0 || width > 8000 || height > 8000 || offset + (long)width * height > data.Length) throw new MapPatchException(ContentMessages.RecipeNotMd3);
            if (type == AttributeLayerType && cellWidth == ZoneGeometry.CellSize && cellHeight == ZoneGeometry.CellSize) return (offset, width, height);
            offset += width * height;
        }

        throw new MapPatchException(ContentMessages.RecipeNotMd3);
    }
}

public static class Md3PointPatch
{
    private const int Signature = 0x5F4E444D;
    private const int HeaderSize = 96;
    private const int LayerCountSlot = 16;
    private const int RegionCountSlot = 17;
    private const int PointCountSlot = 18;
    private const int RegionBytes = 32;
    private const int PointBytes = 24;
    private const int LayerHeaderSize = 20;
    private const int MaxLayers = 64;

    public static byte[] Apply(byte[] md3, PointDiffRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(md3);
        ArgumentNullException.ThrowIfNull(recipe);
        if (md3.Length < HeaderSize || BinaryPrimitives.ReadInt32LittleEndian(md3) != Signature) throw new MapPatchException(ContentMessages.RecipeNotMd3);
        var layers = Slot(md3, LayerCountSlot);
        var regions = Slot(md3, RegionCountSlot);
        var count = Slot(md3, PointCountSlot);
        if (layers is < 0 or > MaxLayers || regions < 0 || count < 0) throw new MapPatchException(ContentMessages.RecipeNotMd3);
        var offset = HeaderSize;
        for (var layer = 0; layer < layers; layer++)
        {
            if (offset + LayerHeaderSize > md3.Length) throw new MapPatchException(ContentMessages.RecipeNotMd3);
            var width = BinaryPrimitives.ReadInt32LittleEndian(md3.AsSpan(offset + 4));
            var height = BinaryPrimitives.ReadInt32LittleEndian(md3.AsSpan(offset + 8));
            if (width <= 0 || height <= 0 || width > 8000 || height > 8000) throw new MapPatchException(ContentMessages.RecipeNotMd3);
            offset += LayerHeaderSize + width * height;
        }

        var pointsAt = (long)offset + (long)regions * RegionBytes;
        if (pointsAt + (long)count * PointBytes > md3.Length) throw new MapPatchException(ContentMessages.RecipeNotMd3);
        var records = new List<byte[]>(count);
        for (var i = 0; i < count; i++) records.Add(md3.AsSpan((int)pointsAt + i * PointBytes, PointBytes).ToArray());
        foreach (var gone in recipe.Remove)
        {
            var at = records.FindIndex(record => Matches(record, gone));
            if (at < 0) throw new MapPatchException(ContentMessages.RecipePointMissing, recipe.Base, gone.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), gone.Type.ToString(System.Globalization.CultureInfo.InvariantCulture));
            records.RemoveAt(at);
        }

        foreach (var added in recipe.Add)
        {
            var record = new byte[PointBytes];
            BinaryPrimitives.WriteInt32LittleEndian(record, added.Id);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(4), added.Type);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(8), added.Param);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(12), added.X);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(16), added.Y);
            records.Add(record);
        }

        var tail = (int)pointsAt + count * PointBytes;
        var output = new byte[(int)pointsAt + records.Count * PointBytes + (md3.Length - tail)];
        md3.AsSpan(0, (int)pointsAt).CopyTo(output);
        for (var i = 0; i < records.Count; i++) records[i].CopyTo(output, (int)pointsAt + i * PointBytes);
        md3.AsSpan(tail).CopyTo(output.AsSpan((int)pointsAt + records.Count * PointBytes));
        BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(4 + PointCountSlot * 4), records.Count);
        return output;
    }

    private static int Slot(byte[] data, int slot) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4 + slot * 4));

    private static bool Matches(byte[] record, RecipePoint point) =>
        BinaryPrimitives.ReadInt32LittleEndian(record) == point.Id
        && BinaryPrimitives.ReadInt32LittleEndian(record.AsSpan(4)) == point.Type
        && BinaryPrimitives.ReadInt32LittleEndian(record.AsSpan(8)) == point.Param
        && BinaryPrimitives.ReadInt32LittleEndian(record.AsSpan(12)) == point.X
        && BinaryPrimitives.ReadInt32LittleEndian(record.AsSpan(16)) == point.Y;
}

public static class LyrObjects
{
    public const uint LayerMagic = 0xC0D0;
    public const int PackHeaderBytes = 12;
    public const int LayerHeaderBytes = 68;
    public const int NameBytes = 32;
    public const int BodySizeOffset = 56;
    public const int ObjectBytes = 56;
    public const int ObjectNameOffset = 16;
    public const int MaxLayers = 64;

    public static byte[] Apply(byte[] lyr, LayerDiffRecipe recipe, bool lenient = false)
    {
        ArgumentNullException.ThrowIfNull(lyr);
        ArgumentNullException.ThrowIfNull(recipe);
        var data = Unpack(lyr);
        var entries = Entries(data);
        var korean = CodePagesEncodingProvider.Instance.GetEncoding(949)!;
        if (lenient && recipe.LayerName is { } wanted && entries.FindIndex(entry => string.Equals(NameAt(data, entry.At, korean), wanted, StringComparison.Ordinal)) is >= 0 and var moved) recipe = recipe with { Layer = moved };
        if (recipe.Layer >= entries.Count) throw new MapPatchException(ContentMessages.RecipeLayerMissing, recipe.Base, MapNumber(recipe.Layer));
        if (recipe.LayerName is not null && !string.Equals(NameAt(data, entries[recipe.Layer].At, korean), recipe.LayerName, StringComparison.Ordinal))
        {
            throw new MapPatchException(ContentMessages.RecipeLayerNameDiffers, recipe.Base, MapNumber(recipe.Layer), recipe.LayerName);
        }

        foreach (var item in recipe.Objects)
        {
            if (korean.GetByteCount(item.Name) >= NameBytes) throw new MapPatchException(ContentMessages.RecipeSpriteName, item.Name);
        }

        return Pack(AddObjects(data, entries, recipe.Layer, recipe.Objects, korean));
    }

    private static byte[] AddObjects(byte[] data, IReadOnlyList<Entry> entries, int layer, IReadOnlyList<GateObject> objects, Encoding korean)
    {
        var output = new MemoryStream();
        var buffer = new byte[4];
        for (var i = 0; i < entries.Count; i++)
        {
            var shift = i > layer ? objects.Count * ObjectBytes : 0;
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, (uint)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i * 4)) + shift));
            output.Write(buffer);
        }

        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var added = i == layer ? objects : [];
            output.Write(data, entry.At, entry.CountAt - entry.At);
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, (uint)(entry.Count + added.Count));
            output.Write(buffer);
            output.Write(data, entry.CountAt + 4, entry.Count * ObjectBytes);
            foreach (var item in added)
            {
                var record = new byte[ObjectBytes];
                BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(4), item.X);
                BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(8), item.Y);
                korean.GetBytes(item.Name).CopyTo(record, ObjectNameOffset);
                output.Write(record);
            }
        }

        return output.ToArray();
    }

    private readonly record struct Entry(int At, int CountAt, int Count);

    private static List<Entry> Entries(byte[] data)
    {
        for (var entries = 1; entries <= MaxLayers && entries * 4 <= data.Length; entries++)
        {
            var offsets = new uint[entries];
            for (var i = 0; i < entries; i++) offsets[i] = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i * 4));
            var ascending = true;
            for (var i = 1; i < entries && ascending; i++) ascending = offsets[i - 1] < offsets[i];
            if (!ascending) continue;
            var tableEnd = entries * 4;
            var found = new List<Entry>(entries);
            var consistent = true;
            for (var i = 0; i < entries && consistent; i++)
            {
                var at = (long)tableEnd + offsets[i];
                if (at + LayerHeaderBytes + 4 > data.Length) { consistent = false; break; }
                var bodySize = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((int)at + BodySizeOffset));
                var countAt = at + LayerHeaderBytes + bodySize;
                if (countAt + 4 > data.Length) { consistent = false; break; }
                var count = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((int)countAt));
                var end = countAt + 4 + (long)count * ObjectBytes;
                var next = i + 1 < entries ? tableEnd + offsets[i + 1] : data.Length;
                if (end != next) { consistent = false; break; }
                found.Add(new Entry((int)at, (int)countAt, count));
            }

            if (consistent) return found;
        }

        throw new MapPatchException(ContentMessages.RecipeNotLyr);
    }

    internal static string NameAt(byte[] data, int at, Encoding korean)
    {
        var end = Array.IndexOf(data, (byte)0, at, NameBytes);
        return korean.GetString(data, at, end < 0 ? NameBytes : end - at);
    }

    internal static byte[] Unpack(byte[] file)
    {
        if (file.Length < PackHeaderBytes || BinaryPrimitives.ReadUInt32LittleEndian(file) != LayerMagic) return file;
        var size = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(4)));
        try
        {
            using var zlib = new ZLibStream(new MemoryStream(file, PackHeaderBytes, file.Length - PackHeaderBytes), CompressionMode.Decompress);
            var output = new byte[size];
            var read = 0;
            while (read < size)
            {
                var step = zlib.Read(output, read, size - read);
                if (step == 0) throw new MapPatchException(ContentMessages.RecipeNotLyr);
                read += step;
            }

            return output;
        }
        catch (InvalidDataException)
        {
            throw new MapPatchException(ContentMessages.RecipeNotLyr);
        }
    }

    internal static byte[] Pack(byte[] unpacked)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, true))
        {
            zlib.Write(unpacked, 0, unpacked.Length);
        }

        var body = compressed.ToArray();
        var file = new byte[PackHeaderBytes + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(file, LayerMagic);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), (uint)unpacked.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), (uint)body.Length);
        body.CopyTo(file, PackHeaderBytes);
        return file;
    }

    internal static string MapNumber(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

public static class LyrTiles
{
    public static byte[] Apply(byte[] lyr, TileDiffRecipe recipe, bool lenient = false)
    {
        ArgumentNullException.ThrowIfNull(lyr);
        ArgumentNullException.ThrowIfNull(recipe);
        var data = LyrObjects.Unpack(lyr);
        IReadOnlyList<MapArt.LayerFile.LayerEntry> entries;
        try
        {
            entries = MapArt.LayerFile.Entries(data);
        }
        catch (InvalidDataException)
        {
            throw new MapPatchException(ContentMessages.RecipeNotLyr);
        }

        var korean = CodePagesEncodingProvider.Instance.GetEncoding(949)!;
        if (lenient && recipe.LayerName is { } wanted && entries.ToList().FindIndex(item => string.Equals(LyrObjects.NameAt(data, item.At, korean), wanted, StringComparison.Ordinal)) is >= 0 and var moved) recipe = recipe with { Layer = moved };
        if (recipe.Layer >= entries.Count) throw new MapPatchException(ContentMessages.RecipeLayerMissing, recipe.Base, LyrObjects.MapNumber(recipe.Layer));
        var entry = entries[recipe.Layer];
        if (recipe.LayerName is not null && !string.Equals(LyrObjects.NameAt(data, entry.At, korean), recipe.LayerName, StringComparison.Ordinal))
        {
            throw new MapPatchException(ContentMessages.RecipeLayerNameDiffers, recipe.Base, LyrObjects.MapNumber(recipe.Layer), recipe.LayerName);
        }

        var tilesX = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(entry.At + MapArt.LayerFile.TilesXOffset));
        var tilesY = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(entry.At + MapArt.LayerFile.TilesYOffset));
        if (tilesX <= 0 || tilesY <= 0 || entry.BodySize != tilesX * tilesY * 4) throw new MapPatchException(ContentMessages.RecipeNotTileLayer, recipe.Base, LyrObjects.MapNumber(recipe.Layer));
        if (tilesX != recipe.TilesX || tilesY != recipe.TilesY) throw new MapPatchException(ContentMessages.RecipeGridDiffers, recipe.Base, tilesX + "x" + tilesY, recipe.TilesX + "x" + recipe.TilesY);
        var output = (byte[])data.Clone();
        var body = entry.At + MapArt.LayerFile.LayerHeaderBytes;
        foreach (var run in recipe.Runs)
        {
            for (var i = 0; i < run.Count; i++)
            {
                var at = body + ((run.Y * tilesX) + run.X + i) * 4;
                if (BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(at)) != run.From)
                {
                    if (lenient) continue;
                    throw new MapPatchException(ContentMessages.RecipeCellDiffers, recipe.Base, (run.X + i).ToString(System.Globalization.CultureInfo.InvariantCulture), run.Y.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }

                BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(at), run.To);
            }
        }

        return LyrObjects.Pack(output);
    }
}
