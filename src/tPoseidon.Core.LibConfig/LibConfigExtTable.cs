using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace tPoseidon.Core.LibConfig;

public static class LibConfigExtTable
{
    private const string CdataOpen = "<![CDATA[";
    private const string CdataClose = "]]>";
    private const string RowOpen = "<ROW>";
    private const string RowClose = "</ROW>";
    private static readonly Regex Field = new(@"<FIELDINFO\s+Name\s*=\s*(['""])(?<name>[^'""]*)\1\s+IsKey\s*=\s*(['""])(?<key>[01])\2\s+DataType\s*=\s*(['""])(?<type>[^'""]*)\3", RegexOptions.CultureInvariant);

    public static LibConfigTableDefinition Parse(string text, string source)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(source);
        var headEnd = text.IndexOf('>', StringComparison.Ordinal);
        if (headEnd < 0 || !text.AsSpan().TrimStart('﻿').StartsWith("<TABLE", StringComparison.Ordinal))
        {
            throw new InvalidDataException("The text is not a libconfig table.");
        }

        var head = text[..headEnd];
        var name = LibConfigXmlStyle.Attribute(head, "name") ?? throw new InvalidDataException("A libconfig table has no name.");
        var infoId = int.Parse(LibConfigXmlStyle.Attribute(head, "TableInfoID") ?? "0", NumberStyles.Integer, CultureInfo.InvariantCulture);
        var firstRow = text.IndexOf(RowOpen, StringComparison.Ordinal);
        var fieldText = firstRow < 0 ? text : text[..firstRow];
        var fields = Field.Matches(fieldText)
            .Select(match => new LibConfigFieldDefinition(match.Groups["name"].Value, match.Groups["key"].Value == "1", match.Groups["type"].Value))
            .ToList();
        if (fields.Count == 0) throw new InvalidDataException($"The libconfig table {name} has no fields.");

        var rows = new List<IReadOnlyList<string>>();
        var position = firstRow;
        while (position >= 0 && position < text.Length)
        {
            var open = text.IndexOf(RowOpen, position, StringComparison.Ordinal);
            if (open < 0) break;
            var close = text.IndexOf(RowClose, open, StringComparison.Ordinal);
            if (close < 0) throw new InvalidDataException($"A row of {name} has no end tag.");
            rows.Add(ReadRow(name, fields, text.AsSpan(open + RowOpen.Length, close - open - RowOpen.Length)));
            position = close + RowClose.Length;
        }

        return new LibConfigTableDefinition(name, source, infoId, fields, rows);
    }

    private static List<string> ReadRow(string table, IReadOnlyList<LibConfigFieldDefinition> fields, ReadOnlySpan<char> row)
    {
        var values = new List<string>(fields.Count);
        var cursor = 0;
        foreach (var field in fields)
        {
            var open = FindElement(row, cursor, field.Name);
            if (open < 0) throw new InvalidDataException($"A row of {table} has no {field.Name} element.");
            cursor = open + 1 + field.Name.Length;
            var tagEnd = row[cursor..].IndexOf('>');
            if (tagEnd < 0) throw new InvalidDataException($"A row of {table} has an unfinished {field.Name} element.");
            var selfClosing = tagEnd > 0 && row[cursor + tagEnd - 1] == '/';
            cursor += tagEnd + 1;
            if (selfClosing)
            {
                values.Add(string.Empty);
                continue;
            }

            var close = row[cursor..].IndexOf("</" + field.Name + ">", StringComparison.Ordinal);
            if (close < 0) throw new InvalidDataException($"A row of {table} has no end tag for {field.Name}.");
            values.Add(Unwrap(row.Slice(cursor, close).ToString()));
            cursor += close + field.Name.Length + 3;
        }

        return values;
    }

    private static int FindElement(ReadOnlySpan<char> row, int from, string name)
    {
        var tag = "<" + name;
        var position = from;
        while (position < row.Length)
        {
            var found = row[position..].IndexOf(tag, StringComparison.Ordinal);
            if (found < 0) return -1;
            var at = position + found;
            var after = at + tag.Length;
            if (after < row.Length && (row[after] is '>' or '/' or ' ')) return at;
            position = after;
        }

        return -1;
    }

    private static string Unwrap(string raw)
    {
        var trimmed = raw.Trim();
        if (trimmed.StartsWith(CdataOpen, StringComparison.Ordinal) && trimmed.EndsWith(CdataClose, StringComparison.Ordinal))
        {
            return trimmed[CdataOpen.Length..^CdataClose.Length];
        }

        return WebUtility.HtmlDecode(trimmed);
    }
}
