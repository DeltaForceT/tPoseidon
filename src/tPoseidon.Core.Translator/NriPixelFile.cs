using System.Buffers.Binary;
using System.IO.Compression;

namespace tPoseidon.Core.Translator;

internal sealed class NriPixelFile
{
    private const uint NoriSignature = 0x49524F4E;
    private const uint GawiSignature = 0x49574147;
    private const uint PaletteSignature = 0x5F4C4150;
    private const uint PackedMagic = 0xA0B0;
    private const int PackedHeader = 12;
    private const int NoriHeader = 40;
    private const int GawiHeader = 44;
    private const int SubHeader = 24;
    private const int PaletteHeader = 32;
    private const int PaletteBytes = 768;
    private const ushort Transparent16 = 0x7C1F;
    private const ushort NextToTransparent16 = 0x7C1E;
    private const int MaxSide = 4096;

    private byte[] _data;
    private readonly bool _packed;
    private readonly int _bits;
    private readonly int[] _starts;

    private NriPixelFile(byte[] data, bool packed, int bits, int[] starts)
    {
        _data = data;
        _packed = packed;
        _bits = bits;
        _starts = starts;
    }

    public int ImageCount => _starts.Length;

    public int Bits => _bits;

    public bool Editable => _bits is 16 or 24;

    public static NriPixelFile? TryOpen(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var packed = file.Length >= PackedHeader && BinaryPrimitives.ReadUInt32LittleEndian(file) == PackedMagic;
        byte[] data;
        try
        {
            data = packed ? Unpack(file) : file.ToArray();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or OverflowException)
        {
            return null;
        }

        if (data.Length < NoriHeader + GawiHeader || U32(data, 0) != NoriSignature || U32(data, NoriHeader) != GawiSignature)
        {
            return null;
        }

        var bits = (int)U32(data, NoriHeader + 8);
        var flags = U32(data, NoriHeader + 16);
        var count = (int)U32(data, NoriHeader + 36);
        if (bits is not (8 or 16 or 24) || count < 0 || count > data.Length / 4)
        {
            return null;
        }

        var table = NoriHeader + GawiHeader;
        if ((flags & 1) != 0)
        {
            if (table + PaletteHeader + PaletteBytes > data.Length || U32(data, table) != PaletteSignature)
            {
                return null;
            }

            table += PaletteHeader + PaletteBytes + (int)U32(data, table + 0x18) * 8;
        }

        var cursor = (long)table + count * 4L;
        var starts = new int[count];
        for (var i = 0; i < count; i++)
        {
            if (cursor + 4 > data.Length)
            {
                return null;
            }

            starts[i] = (int)cursor;
            var subs = (int)U32(data, (int)cursor);
            cursor += 4;
            for (var s = 0; s < subs; s++)
            {
                if (cursor + SubHeader > data.Length)
                {
                    return null;
                }

                cursor += SubHeader + (long)U32(data, (int)cursor);
            }
        }

        return cursor > data.Length ? null : new NriPixelFile(data, packed, bits, starts);
    }

    public bool TryReadImage(int index, out int width, out int height, out byte[] rgba)
    {
        width = height = 0;
        rgba = [];
        if (!Locate(index, out var at, out width, out height, out var packedRows))
        {
            return false;
        }

        if (packedRows)
        {
            return TryDecodeRows(at, width, height, out rgba) && VerifyRows(index, at, width, height, rgba);
        }

        var step = _bits / 8;
        rgba = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            Read(at + i * step, rgba.AsSpan(i * 4, 4));
        }

        return true;
    }

    public bool TryWriteImage(int index, byte[] rgba)
    {
        if (!Locate(index, out var at, out var width, out var height, out var packedRows) || rgba.Length != width * height * 4)
        {
            return false;
        }

        if (packedRows)
        {
            return Splice(index, at, EncodeRows(rgba, width, height));
        }

        var step = _bits / 8;
        for (var i = 0; i < width * height; i++)
        {
            Write(at + i * step, rgba.AsSpan(i * 4, 4));
        }

        return true;
    }

    private bool VerifyRows(int index, int at, int width, int height, byte[] rgba)
    {
        var size = (int)U32(_data, _starts[index] + 4);
        var again = EncodeRows(rgba, width, height);
        if (again.Length == size && _data.AsSpan(at, size).SequenceEqual(again))
        {
            return true;
        }

        var saved = _data;
        _data = again;
        try
        {
            return TryDecodeRows(0, width, height, out var roundTrip) && roundTrip.AsSpan().SequenceEqual(rgba);
        }
        finally
        {
            _data = saved;
        }
    }

    private bool TryDecodeRows(int at, int width, int height, out byte[] rgba)
    {
        var step = _bits / 8;
        rgba = new byte[width * height * 4];
        var cursor = at;
        for (var y = 0; y < height; y++)
        {
            if (cursor + 2 > _data.Length)
            {
                return false;
            }

            var rowBytes = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(cursor, 2));
            var end = cursor + rowBytes;
            if (rowBytes < 2 || end > _data.Length)
            {
                return false;
            }

            var pos = cursor + 2;
            var x = 0;
            while (x < width && pos + 4 <= end)
            {
                x += BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(pos, 2));
                var count = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(pos + 2, 2));
                pos += 4;
                if (x + count > width || pos + count * step > end)
                {
                    return false;
                }

                for (var k = 0; k < count; k++)
                {
                    Read(pos + k * step, rgba.AsSpan((y * width + x + k) * 4, 4));
                }

                pos += count * step;
                x += count;
            }

            cursor = end;
        }

        return true;
    }

    private byte[] EncodeRows(byte[] rgba, int width, int height)
    {
        var step = _bits / 8;
        using var output = new MemoryStream();
        var pixel = new byte[step];
        for (var y = 0; y < height; y++)
        {
            using var row = new MemoryStream();
            var x = 0;
            var previousEnd = 0;
            while (x < width)
            {
                while (x < width && rgba[(y * width + x) * 4 + 3] < 128)
                {
                    x++;
                }

                var start = x;
                while (x < width && rgba[(y * width + x) * 4 + 3] >= 128)
                {
                    x++;
                }

                if (x == start)
                {
                    break;
                }

                var head = new byte[4];
                BinaryPrimitives.WriteUInt16LittleEndian(head, (ushort)(start - previousEnd));
                BinaryPrimitives.WriteUInt16LittleEndian(head.AsSpan(2), (ushort)(x - start));
                row.Write(head);
                for (var k = start; k < x; k++)
                {
                    EncodePixel(rgba.AsSpan((y * width + k) * 4, 4), pixel);
                    row.Write(pixel);
                }

                previousEnd = x;
            }

            var length = new byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(length, (ushort)(row.Length + 2));
            output.Write(length);
            row.Position = 0;
            row.CopyTo(output);
        }

        return output.ToArray();
    }

    private void EncodePixel(ReadOnlySpan<byte> pixel, byte[] target)
    {
        if (_bits == 16)
        {
            var value = (ushort)((pixel[0] >> 3 << 10) | (pixel[1] >> 3 << 5) | (pixel[2] >> 3));
            if (value == Transparent16)
            {
                value = NextToTransparent16;
            }

            BinaryPrimitives.WriteUInt16LittleEndian(target, value);
            return;
        }

        var red = pixel[0];
        var green = pixel[1];
        var blue = pixel[2];
        if (red == 255 && green == 0 && blue == 255)
        {
            blue = 254;
        }

        target[0] = blue;
        target[1] = green;
        target[2] = red;
    }

    private bool Splice(int index, int at, byte[] encoded)
    {
        var sub = at - SubHeader;
        var old = (int)U32(_data, sub);
        var delta = encoded.Length - old;
        var result = new byte[_data.Length + delta];
        Array.Copy(_data, 0, result, 0, at);
        encoded.CopyTo(result, at);
        Array.Copy(_data, at + old, result, at + encoded.Length, _data.Length - at - old);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(sub), (uint)encoded.Length);
        if (delta != 0)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(0x24), (uint)(U32(result, 0x24) + delta));
            BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(NoriHeader + 40), (uint)(U32(result, NoriHeader + 40) + delta));
            for (var j = index + 1; j < _starts.Length; j++)
            {
                _starts[j] += delta;
            }
        }

        _data = result;
        return true;
    }

    public byte[] ToBytes() => _packed ? Pack(_data) : _data;

    private bool Locate(int index, out int at, out int width, out int height) => Locate(index, out at, out width, out height, out var packedRows) && !packedRows;

    private bool Locate(int index, out int at, out int width, out int height, out bool packedRows)
    {
        at = width = height = 0;
        packedRows = false;
        if (!Editable || index < 0 || index >= _starts.Length)
        {
            return false;
        }

        var start = _starts[index];
        if ((int)U32(_data, start) < 1)
        {
            return false;
        }

        var sub = start + 4;
        var size = (int)U32(_data, sub);
        width = (int)U32(_data, sub + 4);
        height = (int)U32(_data, sub + 8);
        if (width is < 1 or > MaxSide || height is < 1 or > MaxSide)
        {
            return false;
        }

        at = sub + SubHeader;
        packedRows = size != width * height * (_bits / 8);
        return !packedRows || (long)at + size <= _data.Length;
    }

    private void Read(int at, Span<byte> target)
    {
        if (_bits == 16)
        {
            var value = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(at, 2));
            if (value == Transparent16)
            {
                target.Clear();
                return;
            }

            target[0] = Expand5((value >> 10) & 0x1F);
            target[1] = Expand5((value >> 5) & 0x1F);
            target[2] = Expand5(value & 0x1F);
            target[3] = 255;
            return;
        }

        if (_data[at] == 255 && _data[at + 1] == 0 && _data[at + 2] == 255)
        {
            target.Clear();
            return;
        }

        target[0] = _data[at + 2];
        target[1] = _data[at + 1];
        target[2] = _data[at];
        target[3] = 255;
    }

    private void Write(int at, ReadOnlySpan<byte> pixel)
    {
        var clear = pixel[3] < 128;
        if (_bits == 16)
        {
            var value = clear ? Transparent16 : (ushort)((pixel[0] >> 3 << 10) | (pixel[1] >> 3 << 5) | (pixel[2] >> 3));
            if (!clear && value == Transparent16)
            {
                value = NextToTransparent16;
            }

            BinaryPrimitives.WriteUInt16LittleEndian(_data.AsSpan(at, 2), value);
            return;
        }

        var (red, green, blue) = clear ? ((byte)255, (byte)0, (byte)255) : (pixel[0], pixel[1], pixel[2]);
        if (!clear && red == 255 && green == 0 && blue == 255)
        {
            blue = 254;
        }

        _data[at] = blue;
        _data[at + 1] = green;
        _data[at + 2] = red;
    }

    private static byte Expand5(int channel) => (byte)((channel << 3) | (channel >> 2));

    private static uint U32(byte[] data, int at) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at, 4));

    private static byte[] Unpack(byte[] file)
    {
        var size = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(4)));
        using var zlib = new ZLibStream(new MemoryStream(file, PackedHeader, file.Length - PackedHeader), CompressionMode.Decompress);
        var output = new byte[size];
        var read = 0;
        while (read < size)
        {
            var step = zlib.Read(output, read, size - read);
            if (step == 0)
            {
                throw new InvalidDataException("The packed file ends before its declared size.");
            }

            read += step;
        }

        return output;
    }

    private static byte[] Pack(byte[] unpacked)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, true))
        {
            zlib.Write(unpacked, 0, unpacked.Length);
        }

        var body = compressed.ToArray();
        var file = new byte[PackedHeader + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(file, PackedMagic);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), (uint)unpacked.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), (uint)body.Length);
        body.CopyTo(file, PackedHeader);
        return file;
    }
}
