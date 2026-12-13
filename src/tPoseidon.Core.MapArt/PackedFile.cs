using System.Buffers.Binary;
using System.IO.Compression;

namespace tPoseidon.Core.MapArt;

public static class PackedFile
{
    public const uint LayerMagic = 0xC0D0;
    public const uint SpriteBankMagic = 0xA0B0;
    public const uint TileSetMagic = 0xE0F0;
    public const int HeaderBytes = 12;

    public static byte[] Unpack(byte[] file, uint magic)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.Length < HeaderBytes || BinaryPrimitives.ReadUInt32LittleEndian(file) != magic) return file;
        var size = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(4)));
        using var zlib = new ZLibStream(new MemoryStream(file, HeaderBytes, file.Length - HeaderBytes), CompressionMode.Decompress);
        var output = new byte[size];
        var read = 0;
        while (read < size)
        {
            var step = zlib.Read(output, read, size - read);
            if (step == 0) throw new InvalidDataException("The packed file ends before its declared size.");
            read += step;
        }
        return output;
    }
}
