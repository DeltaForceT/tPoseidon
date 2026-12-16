using System.Text;

namespace tPoseidon.Core.Translator;

internal enum LineKind
{
    Other,
    Table,
    Field,
    RowStart,
    RowEnd,
    Cell,
}

internal readonly record struct XmlLine(LineKind Kind, int Indent, int ContentEnd, string Name, int ValueStart, int ValueLength, bool Cdata, bool IsKey, string DataType);

internal static class LibConfigLines
{
    private static readonly byte[] CdataOpen = "<![CDATA["u8.ToArray();
    private static readonly byte[] CdataClose = "]]>"u8.ToArray();

    public static ReadOnlySpan<byte> Next(ReadOnlySpan<byte> xml, ref int position)
    {
        var feed = xml[position..].IndexOf((byte)'\n');
        var length = feed < 0 ? xml.Length - position : feed + 1;
        var line = xml.Slice(position, length);
        position += length;
        return line;
    }

    public static XmlLine Parse(ReadOnlySpan<byte> line)
    {
        var end = line.Length;
        while (end > 0 && line[end - 1] is (byte)'\n' or (byte)'\r')
        {
            end--;
        }

        var indent = 0;
        while (indent < end && line[indent] is (byte)'\t' or (byte)' ')
        {
            indent++;
        }

        var content = line[indent..end];
        if (content.Length < 3 || content[0] != (byte)'<')
        {
            return new XmlLine(LineKind.Other, indent, end, string.Empty, 0, 0, false, false, string.Empty);
        }

        if (content.SequenceEqual("<ROW>"u8))
        {
            return new XmlLine(LineKind.RowStart, indent, end, string.Empty, 0, 0, false, false, string.Empty);
        }

        if (content.SequenceEqual("</ROW>"u8))
        {
            return new XmlLine(LineKind.RowEnd, indent, end, string.Empty, 0, 0, false, false, string.Empty);
        }

        if (content.StartsWith("<TABLE "u8))
        {
            var text = Encoding.UTF8.GetString(content);
            return new XmlLine(LineKind.Table, indent, end, Attribute(text, "name") ?? string.Empty, 0, 0, false, false, string.Empty);
        }

        if (content.StartsWith("<FIELDINFO "u8))
        {
            var text = Encoding.UTF8.GetString(content);
            return new XmlLine(LineKind.Field, indent, end, Attribute(text, "Name") ?? string.Empty, 0, 0, false, Attribute(text, "IsKey") == "1", Attribute(text, "DataType") ?? string.Empty);
        }

        var close = content.IndexOf((byte)'>');
        if (close < 2 || content[1] == (byte)'/' || content[1] == (byte)'!' || content[1] == (byte)'?')
        {
            return new XmlLine(LineKind.Other, indent, end, string.Empty, 0, 0, false, false, string.Empty);
        }

        var tag = content[1..close];
        if (tag.IndexOf((byte)' ') >= 0 || tag[^1] == (byte)'/')
        {
            return new XmlLine(LineKind.Other, indent, end, string.Empty, 0, 0, false, false, string.Empty);
        }

        Span<byte> closing = stackalloc byte[tag.Length + 3];
        closing[0] = (byte)'<';
        closing[1] = (byte)'/';
        tag.CopyTo(closing[2..]);
        closing[^1] = (byte)'>';
        if (!content.EndsWith(closing))
        {
            return new XmlLine(LineKind.Other, indent, end, string.Empty, 0, 0, false, false, string.Empty);
        }

        var valueStart = indent + close + 1;
        var valueLength = content.Length - close - 1 - closing.Length;
        var value = line.Slice(valueStart, valueLength);
        var cdata = value.Length >= CdataOpen.Length + CdataClose.Length && value.StartsWith(CdataOpen) && value.EndsWith(CdataClose);
        return new XmlLine(LineKind.Cell, indent, end, Encoding.ASCII.GetString(tag), valueStart, valueLength, cdata, false, string.Empty);
    }

    public static string Decode(ReadOnlySpan<byte> line, XmlLine parsed)
    {
        var value = line.Slice(parsed.ValueStart, parsed.ValueLength);
        if (parsed.Cdata)
        {
            value = value[CdataOpen.Length..^CdataClose.Length];
            return Encoding.UTF8.GetString(value);
        }

        var text = Encoding.UTF8.GetString(value);
        return text.Contains('&', StringComparison.Ordinal) ? text.Replace("&lt;", "<", StringComparison.Ordinal).Replace("&gt;", ">", StringComparison.Ordinal).Replace("&quot;", "\"", StringComparison.Ordinal).Replace("&apos;", "'", StringComparison.Ordinal).Replace("&amp;", "&", StringComparison.Ordinal) : text;
    }

    public static ReadOnlySpan<byte> Terminator(ReadOnlySpan<byte> line, XmlLine parsed) => line[parsed.ContentEnd..];

    public static ReadOnlySpan<byte> CdataBody(ReadOnlySpan<byte> line, XmlLine parsed) => line.Slice(parsed.ValueStart + CdataOpen.Length, parsed.ValueLength - CdataOpen.Length - CdataClose.Length);

    public static byte[] Cell(ReadOnlySpan<byte> line, XmlLine parsed, string text)
    {
        var body = Encoding.UTF8.GetBytes(text);
        var tag = Encoding.ASCII.GetBytes(parsed.Name);
        var terminator = Terminator(line, parsed);
        var result = new byte[parsed.Indent + 1 + tag.Length + 1 + CdataOpen.Length + body.Length + CdataClose.Length + 2 + tag.Length + 1 + terminator.Length];
        var at = 0;
        line[..parsed.Indent].CopyTo(result);
        at += parsed.Indent;
        result[at++] = (byte)'<';
        tag.CopyTo(result, at);
        at += tag.Length;
        result[at++] = (byte)'>';
        CdataOpen.CopyTo(result, at);
        at += CdataOpen.Length;
        body.CopyTo(result, at);
        at += body.Length;
        CdataClose.CopyTo(result, at);
        at += CdataClose.Length;
        result[at++] = (byte)'<';
        result[at++] = (byte)'/';
        tag.CopyTo(result, at);
        at += tag.Length;
        result[at++] = (byte)'>';
        terminator.CopyTo(result.AsSpan(at));
        return result;
    }

    private static string? Attribute(string text, string name)
    {
        var search = name + "=";
        var position = 0;
        while (position < text.Length)
        {
            var found = text.IndexOf(search, position, StringComparison.Ordinal);
            if (found < 0)
            {
                return null;
            }

            var before = found == 0 ? ' ' : text[found - 1];
            var valueAt = found + search.Length;
            if (!char.IsLetter(before) && valueAt < text.Length && text[valueAt] is '\'' or '"')
            {
                var quote = text[valueAt];
                var stop = text.IndexOf(quote, valueAt + 1);
                return stop < 0 ? null : text[(valueAt + 1)..stop];
            }

            position = found + search.Length;
        }

        return null;
    }
}
