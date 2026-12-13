using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace tPoseidon.Core.LibConfig;

public static class LibConfigExtFile
{
    public const string FileName = "libconfig_ext.dat";
    public const int HeaderBytes = 44;
    public const int IndexRecordBytes = 272;
    public const int CountOffset = 28;
    public const int ChunkHeaderBytes = 8;
    public const int ContinuedChunkLength = 1_048_576;

    private static readonly byte[] Magic = [(byte)'D', (byte)'A', (byte)'T', 0, (byte)'T', (byte)'R', 0, 0];
    private static readonly Regex TableName = new(@"<TABLE\s+name\s*=\s*(['""])(?<name>[^'""]+)\1", RegexOptions.CultureInvariant);
    private static readonly byte[] ByteOrderMark = [0xEF, 0xBB, 0xBF];

    public static string? LocateBeside(string libconfigPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(libconfigPath);
        var folder = Path.GetDirectoryName(Path.GetFullPath(libconfigPath));
        if (string.IsNullOrEmpty(folder)) return null;
        var candidate = Path.Combine(folder, FileName);
        return File.Exists(candidate) ? candidate : null;
    }

    public static IReadOnlyDictionary<string, string> ReadTables(ReadOnlySpan<byte> file, Func<string, bool> wanted)
    {
        ArgumentNullException.ThrowIfNull(wanted);
        if (file.Length < HeaderBytes || !file[..Magic.Length].SequenceEqual(Magic))
        {
            throw new InvalidDataException("The file is not a libconfig_ext container.");
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(file[CountOffset..]);
        var position = (long)HeaderBytes + (count + 1L) * IndexRecordBytes;
        if (position > file.Length) throw new InvalidDataException("The libconfig_ext index runs past the end of the file.");
        var tables = new Dictionary<string, string>(StringComparer.Ordinal);
        StringBuilder? current = null;
        string? currentName = null;
        var continued = false;
        while (position < file.Length)
        {
            if (position + ChunkHeaderBytes > file.Length) throw new InvalidDataException("A libconfig_ext chunk header is cut off.");
            var at = (int)position;
            var textLength = BinaryPrimitives.ReadUInt32LittleEndian(file[at..]);
            var payloadLength = BinaryPrimitives.ReadUInt32LittleEndian(file[(at + 4)..]);
            if (position + ChunkHeaderBytes + payloadLength > file.Length) throw new InvalidDataException("A libconfig_ext chunk runs past the end of the file.");
            var payload = file.Slice(at + ChunkHeaderBytes, (int)payloadLength);
            position += ChunkHeaderBytes + payloadLength;
            var continuesPrevious = continued;
            continued = textLength == ContinuedChunkLength;

            if (continuesPrevious)
            {
                if (current is null) continue;
                current.Append(Decode(payload, textLength));
                if (!continued) Finish(tables, currentName!, current, ref current);
                continue;
            }

            var text = Decode(payload, textLength);
            var name = NameOf(text);
            if (name is null || !wanted(name) || tables.ContainsKey(name))
            {
                current = null;
                continue;
            }

            currentName = name;
            current = new StringBuilder(text, (int)Math.Min(int.MaxValue, textLength * 2L));
            if (!continued) Finish(tables, currentName, current, ref current);
        }

        return tables;
    }

    private static void Finish(Dictionary<string, string> tables, string name, StringBuilder builder, ref StringBuilder? current)
    {
        tables[name] = builder.ToString();
        current = null;
    }

    private static string? NameOf(string text)
    {
        var head = text.Length > 512 ? text[..512] : text;
        var match = TableName.Match(head);
        return match.Success ? match.Groups["name"].Value : null;
    }

    private static string Decode(ReadOnlySpan<byte> payload, uint textLength)
    {
        if (textLength > int.MaxValue) throw new InvalidDataException("A libconfig_ext chunk is too large.");
        var buffer = new byte[textLength];
        if (!BrotliDecoder.TryDecompress(payload, buffer, out var written) || written != buffer.Length)
        {
            throw new InvalidDataException("A libconfig_ext chunk does not decode to its stated length.");
        }

        var start = buffer.AsSpan().StartsWith(ByteOrderMark) ? ByteOrderMark.Length : 0;
        return Encoding.UTF8.GetString(buffer, start, buffer.Length - start);
    }
}
