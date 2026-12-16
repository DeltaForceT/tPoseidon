using System.Security.Cryptography;
using System.Text;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Core.Translator;

public sealed record PackPatchResult(byte[] Index, string XmlSha256, int Tables, int Cells);

public static class OverridePackPatcher
{
    public static PackPatchResult Patch(ReadOnlySpan<byte> xml, OverridePack pack, Stream dat, string keyField, IReadOnlyDictionary<string, string>? tableKeys = null)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(dat);
        ArgumentException.ThrowIfNullOrEmpty(keyField);
        var encoder = new LibConfigStreamEncoder(dat);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var matched = new HashSet<(string Table, string Row, string Field)>();
        var table = string.Empty;
        var inRow = false;
        var rowLines = new List<(int Start, int Length)>();
        var position = 0;
        while (position < xml.Length)
        {
            var start = position;
            var line = LibConfigLines.Next(xml, ref position);
            if (inRow)
            {
                rowLines.Add((start, line.Length));
                if (line.Length >= 6 && LibConfigLines.Parse(line).Kind == LineKind.RowEnd)
                {
                    inRow = false;
                    FlushRow(xml, rowLines, table, tableKeys?.GetValueOrDefault(table) ?? keyField, pack, matched, encoder, hash);
                    rowLines.Clear();
                }

                continue;
            }

            var parsed = LibConfigLines.Parse(line);
            if (parsed.Kind == LineKind.Table)
            {
                table = parsed.Name;
            }
            else if (parsed.Kind == LineKind.RowStart && pack.HasTable(table))
            {
                inRow = true;
                rowLines.Add((start, line.Length));
                continue;
            }

            Emit(line, encoder, hash);
        }

        foreach (var (start, length) in rowLines)
        {
            Emit(xml.Slice(start, length), encoder, hash);
        }

        var index = encoder.Finish();
        return new PackPatchResult(index, Convert.ToHexString(hash.GetHashAndReset()), encoder.Tables, matched.Count);
    }

    private static void FlushRow(ReadOnlySpan<byte> xml, List<(int Start, int Length)> rowLines, string table, string keyField, OverridePack pack, HashSet<(string, string, string)> matched, LibConfigStreamEncoder encoder, IncrementalHash hash)
    {
        var key = string.Empty;
        foreach (var (start, length) in rowLines)
        {
            var line = xml.Slice(start, length);
            var parsed = LibConfigLines.Parse(line);
            if (parsed.Kind == LineKind.Cell && parsed.Name == keyField)
            {
                key = LibConfigLines.Decode(line, parsed).Trim();
                break;
            }
        }

        var fields = pack.TryGetRow(table, key, out var found) ? found : null;
        foreach (var (start, length) in rowLines)
        {
            var line = xml.Slice(start, length);
            if (fields is null)
            {
                Emit(line, encoder, hash);
                continue;
            }

            var parsed = LibConfigLines.Parse(line);
            if (parsed.Kind == LineKind.Cell && fields.TryGetValue(parsed.Name, out var value))
            {
                matched.Add((table, key, parsed.Name));
                Emit(parsed.Cdata ? LibConfigLines.Cell(line, parsed, value) : Plain(line, parsed, value), encoder, hash);
            }
            else
            {
                Emit(line, encoder, hash);
            }
        }
    }

    private static byte[] Plain(ReadOnlySpan<byte> line, XmlLine parsed, string value)
    {
        var tag = Encoding.ASCII.GetBytes(parsed.Name);
        var body = Encoding.UTF8.GetBytes(value);
        var terminator = LibConfigLines.Terminator(line, parsed);
        var result = new byte[parsed.Indent + 1 + tag.Length + 1 + body.Length + 2 + tag.Length + 1 + terminator.Length];
        var at = 0;
        line[..parsed.Indent].CopyTo(result);
        at += parsed.Indent;
        result[at++] = (byte)'<';
        tag.CopyTo(result, at);
        at += tag.Length;
        result[at++] = (byte)'>';
        body.CopyTo(result, at);
        at += body.Length;
        result[at++] = (byte)'<';
        result[at++] = (byte)'/';
        tag.CopyTo(result, at);
        at += tag.Length;
        result[at++] = (byte)'>';
        terminator.CopyTo(result.AsSpan(at));
        return result;
    }

    private static void Emit(ReadOnlySpan<byte> line, LibConfigStreamEncoder encoder, IncrementalHash hash)
    {
        hash.AppendData(line);
        encoder.WriteLine(line);
    }
}
