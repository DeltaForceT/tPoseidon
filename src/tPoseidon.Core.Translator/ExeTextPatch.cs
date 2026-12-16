using System.Buffers.Binary;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace tPoseidon.Core.Translator;

public sealed record ExeString(int Offset, string Korean, int Bytes, string Use);

public sealed record ExeEdit(
    [property: JsonPropertyName("offset")] int Offset,
    [property: JsonPropertyName("original")] string Original,
    [property: JsonPropertyName("patched")] string Patched);

public sealed record ExeRejection(string Korean, string Text, int Needed, int Capacity);

public sealed record ExePlan(IReadOnlyList<ExeEdit> Edits, IReadOnlyList<ExeRejection> TooLong, int NoWording, int NotFound, int Total);

public static class ExeTextPatch
{
    private const int Alignment = 4;

    public static IReadOnlyList<ExeString> Catalog()
    {
        using var stream = typeof(ExeTextPatch).Assembly.GetManifestResourceStream("ExeStrings.json")!;
        using var document = JsonDocument.Parse(stream);
        return [.. document.RootElement.EnumerateArray().Select(item => new ExeString(
            Convert.ToInt32(item.GetProperty("offset").GetString()!, 16),
            item.GetProperty("k").GetString()!,
            item.GetProperty("bytes").GetInt32(),
            item.GetProperty("use").GetString()!))];
    }

    public static ExePlan Plan(ReadOnlySpan<byte> executable, Func<string, string?> lookup, CodePageMapper mapper, IReadOnlyList<ExeString>? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(mapper);
        catalog ??= Catalog();
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var korean = Encoding.GetEncoding(949, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        var target = Encoding.GetEncoding(mapper.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        var image = PeImage.Read(executable);
        var edits = new List<ExeEdit>();
        var tooLong = new List<ExeRejection>();
        var noWording = 0;
        var notFound = 0;
        foreach (var entry in catalog)
        {
            var original = korean.GetBytes(entry.Korean);
            if (!IsString(executable, entry.Offset, original))
            {
                notFound++;
                continue;
            }

            if (lookup(entry.Korean) is not { } text)
            {
                noWording++;
                continue;
            }

            byte[] encoded;
            try
            {
                encoded = target.GetBytes(mapper.Map(text));
            }
            catch (EncoderFallbackException)
            {
                tooLong.Add(new ExeRejection(entry.Korean, text, -1, original.Length + 1));
                continue;
            }

            if (Array.IndexOf(encoded, (byte)0) >= 0)
            {
                tooLong.Add(new ExeRejection(entry.Korean, text, -1, original.Length + 1));
                continue;
            }

            var capacity = original.Length + 1 + FreePadding(executable, image, entry.Offset + original.Length + 1, catalog);
            if (encoded.Length + 1 > capacity)
            {
                tooLong.Add(new ExeRejection(entry.Korean, text, encoded.Length + 1, capacity));
                continue;
            }

            var span = Math.Max(original.Length + 1, encoded.Length + 1);
            var before = executable.Slice(entry.Offset, span).ToArray();
            var after = new byte[span];
            encoded.CopyTo(after, 0);
            if (!before.AsSpan().SequenceEqual(after))
            {
                edits.Add(new ExeEdit(entry.Offset, Convert.ToHexString(before), Convert.ToHexString(after)));
            }
        }

        return new ExePlan(edits, tooLong, noWording, notFound, catalog.Count);
    }

    public static bool Recognises(ReadOnlySpan<byte> executable, IReadOnlyList<ExeString>? catalog = null)
    {
        catalog ??= Catalog();
        var korean = Encoding.GetEncoding(949, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        var found = 0;
        foreach (var entry in catalog)
        {
            if (IsString(executable, entry.Offset, korean.GetBytes(entry.Korean)))
            {
                found++;
            }
        }

        return catalog.Count > 0 && found * 2 >= catalog.Count;
    }

    public static int Write(Span<byte> executable, IReadOnlyList<ExeEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(edits);
        var written = 0;
        foreach (var edit in edits)
        {
            var original = Convert.FromHexString(edit.Original);
            var patched = Convert.FromHexString(edit.Patched);
            if (edit.Offset < 0 || edit.Offset + original.Length > executable.Length || !executable.Slice(edit.Offset, original.Length).SequenceEqual(original))
            {
                throw new InvalidOperationException("The client program is not the one the text patch expects.");
            }

            patched.CopyTo(executable.Slice(edit.Offset, patched.Length));
            written++;
        }

        return written;
    }

    public static int Revert(Span<byte> executable, IReadOnlyList<ExeEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(edits);
        var reverted = 0;
        foreach (var edit in edits)
        {
            var original = Convert.FromHexString(edit.Original);
            var patched = Convert.FromHexString(edit.Patched);
            if (edit.Offset < 0 || edit.Offset + patched.Length > executable.Length || !executable.Slice(edit.Offset, patched.Length).SequenceEqual(patched))
            {
                continue;
            }

            original.CopyTo(executable.Slice(edit.Offset, original.Length));
            reverted++;
        }

        return reverted;
    }

    private static bool IsString(ReadOnlySpan<byte> executable, int offset, byte[] text) =>
        offset > 0 && offset + text.Length < executable.Length && executable.Slice(offset, text.Length).SequenceEqual(text) && executable[offset + text.Length] == 0;

    private static int FreePadding(ReadOnlySpan<byte> executable, PeImage? image, int from, IReadOnlyList<ExeString> catalog)
    {
        if (image is null)
        {
            return 0;
        }

        var end = (from + Alignment - 1) / Alignment * Alignment;
        if (end <= from || end > executable.Length)
        {
            return 0;
        }

        for (var i = from; i < end; i++)
        {
            if (executable[i] != 0 || catalog.Any(entry => entry.Offset == i))
            {
                return 0;
            }
        }

        var start = image.AddressOf(from);
        if (start is null)
        {
            return 0;
        }

        for (var i = 0; i < end - from; i++)
        {
            if (image.IsPointerTarget(start.Value + (uint)i))
            {
                return i;
            }
        }

        return end - from;
    }

    private sealed class PeImage
    {
        private readonly List<(uint Address, uint Size, uint Raw)> _sections = [];
        private readonly HashSet<uint> _targets = [];

        public static PeImage? Read(ReadOnlySpan<byte> executable)
        {
            if (executable.Length < 0x40 || executable[0] != 'M' || executable[1] != 'Z')
            {
                return null;
            }

            var pe = BinaryPrimitives.ReadInt32LittleEndian(executable.Slice(0x3C, 4));
            if (pe < 0x40 || pe + 24 + 96 + 8 * 6 > executable.Length || executable[pe] != 'P' || executable[pe + 1] != 'E')
            {
                return null;
            }

            var sections = BinaryPrimitives.ReadUInt16LittleEndian(executable.Slice(pe + 6, 2));
            var optionalSize = BinaryPrimitives.ReadUInt16LittleEndian(executable.Slice(pe + 20, 2));
            var baseAddress = BinaryPrimitives.ReadUInt32LittleEndian(executable.Slice(pe + 24 + 28, 4));
            var image = new PeImage();
            for (var i = 0; i < sections; i++)
            {
                var header = pe + 24 + optionalSize + 40 * i;
                if (header + 40 > executable.Length)
                {
                    return null;
                }

                var rawSize = BinaryPrimitives.ReadUInt32LittleEndian(executable.Slice(header + 16, 4));
                var rawStart = BinaryPrimitives.ReadUInt32LittleEndian(executable.Slice(header + 20, 4));
                var virtualStart = BinaryPrimitives.ReadUInt32LittleEndian(executable.Slice(header + 12, 4));
                image._sections.Add((baseAddress + virtualStart, rawSize, rawStart));
            }

            var relocations = pe + 24 + 96 + 8 * 5;
            var tableAddress = BinaryPrimitives.ReadUInt32LittleEndian(executable.Slice(relocations, 4));
            var tableSize = BinaryPrimitives.ReadUInt32LittleEndian(executable.Slice(relocations + 4, 4));
            if (tableAddress == 0 || tableSize == 0 || image.OffsetOf(baseAddress + tableAddress) is not { } table || (long)table + tableSize > executable.Length)
            {
                return null;
            }

            var cursor = table;
            var limit = table + (int)tableSize;
            while (cursor + 8 <= limit)
            {
                var page = BinaryPrimitives.ReadUInt32LittleEndian(executable.Slice(cursor, 4));
                var block = BinaryPrimitives.ReadInt32LittleEndian(executable.Slice(cursor + 4, 4));
                if (block < 8 || cursor + block > limit)
                {
                    break;
                }

                for (var entry = 8; entry + 2 <= block; entry += 2)
                {
                    var value = BinaryPrimitives.ReadUInt16LittleEndian(executable.Slice(cursor + entry, 2));
                    if (value >> 12 != 3)
                    {
                        continue;
                    }

                    var at = image.OffsetOf(baseAddress + page + (uint)(value & 0xFFF));
                    if (at is { } slot && slot + 4 <= executable.Length)
                    {
                        image._targets.Add(BinaryPrimitives.ReadUInt32LittleEndian(executable.Slice(slot, 4)));
                    }
                }

                cursor += block;
            }

            return image;
        }

        public uint? AddressOf(int offset)
        {
            foreach (var (address, size, raw) in _sections)
            {
                if (offset >= raw && offset < (long)raw + size)
                {
                    return address + (uint)(offset - raw);
                }
            }

            return null;
        }

        public int? OffsetOf(uint address)
        {
            foreach (var (start, size, raw) in _sections)
            {
                if (address >= start && address < (long)start + size)
                {
                    return (int)(raw + address - start);
                }
            }

            return null;
        }

        public bool IsPointerTarget(uint address) => _targets.Contains(address);
    }
}
