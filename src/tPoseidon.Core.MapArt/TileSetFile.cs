using System.Buffers.Binary;

namespace tPoseidon.Core.MapArt;

public sealed class TileSet
{
    public const int TileSide = 32;
    public const int TileUnits = TileSide * TileSide;
    public const ushort Transparent555 = 0x7C1F;

    public required int Columns { get; init; }
    public required int Rows { get; init; }
    public required ushort[] Pixels { get; init; }
    public int TileCount => Columns * Rows;

    public ReadOnlySpan<ushort> Tile(int index) => Pixels.AsSpan(index * TileUnits, TileUnits);
}

public static class TileSetFile
{
    public const int MaxTileSets = 256;

    public static IReadOnlyList<TileSet> Read(byte[] tilFile)
    {
        ArgumentNullException.ThrowIfNull(tilFile);
        var data = PackedFile.Unpack(tilFile, PackedFile.TileSetMagic);
        for (var count = 1; count <= MaxTileSets && count * 4 <= data.Length; count++)
        {
            if (TryRead(data, count) is { } sets) return sets;
        }

        throw new InvalidDataException("The tile set file layout is not recognised.");
    }

    private static List<TileSet>? TryRead(byte[] data, int count)
    {
        var tableEnd = count * 4;
        var offsets = new long[count];
        for (var i = 0; i < count; i++)
        {
            offsets[i] = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i * 4));
            if (i > 0 && offsets[i] <= offsets[i - 1]) return null;
        }

        if (offsets[0] != 0) return null;
        var sets = new List<TileSet>(count);
        for (var i = 0; i < count; i++)
        {
            var at = tableEnd + offsets[i];
            if (at + 12 > data.Length) return null;
            var size = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan((int)at));
            var columns = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan((int)at + 4));
            var rows = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan((int)at + 8));
            if (columns <= 0 || rows <= 0 || (long)columns * rows * TileSet.TileUnits * 2 != size) return null;
            var end = at + 12 + size;
            var next = i + 1 < count ? tableEnd + offsets[i + 1] : data.Length;
            if (end != next) return null;
            var pixels = new ushort[size / 2];
            Buffer.BlockCopy(data, (int)at + 12, pixels, 0, size);
            sets.Add(new TileSet { Columns = columns, Rows = rows, Pixels = pixels });
        }

        return sets;
    }
}
